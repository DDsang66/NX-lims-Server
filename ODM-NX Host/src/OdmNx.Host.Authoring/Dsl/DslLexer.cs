using System.Globalization;
using System.Text;

namespace OdmNx.Host.Authoring.Dsl;

internal enum DslTokenKind
{
    Identifier,
    Number,
    String,
    Symbol,
    EndOfFile
}

internal sealed record DslToken(
    DslTokenKind Kind,
    string Text,
    object? Value,
    int Line,
    int Column);

internal sealed class AuthoringDslException : Exception
{
    public AuthoringDslException(string code, string message, int line, int column)
        : base(message)
    {
        Code = code;
        Line = line;
        Column = column;
    }

    public string Code { get; }
    public int Line { get; }
    public int Column { get; }
}

internal static class DslLexer
{
    public static List<DslToken> Tokenize(string text)
    {
        var tokens = new List<DslToken>();
        var index = 0;
        var line = 1;
        var column = 1;

        while (index < text.Length)
        {
            var ch = text[index];

            if (char.IsWhiteSpace(ch))
            {
                Advance(text, ref index, ref line, ref column);
                continue;
            }

            if (ch == '/' && index + 1 < text.Length && text[index + 1] == '/')
            {
                while (index < text.Length && text[index] != '\n')
                    Advance(text, ref index, ref line, ref column);
                continue;
            }

            if (ch == '/' && index + 1 < text.Length && text[index + 1] == '*')
            {
                var startLine = line;
                var startColumn = column;
                Advance(text, ref index, ref line, ref column);
                Advance(text, ref index, ref line, ref column);
                var closed = false;
                while (index < text.Length)
                {
                    if (text[index] == '*' && index + 1 < text.Length && text[index + 1] == '/')
                    {
                        Advance(text, ref index, ref line, ref column);
                        Advance(text, ref index, ref line, ref column);
                        closed = true;
                        break;
                    }

                    Advance(text, ref index, ref line, ref column);
                }

                if (!closed)
                {
                    throw new AuthoringDslException(
                        Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
                        "Unterminated block comment.",
                        startLine,
                        startColumn);
                }

                continue;
            }

            if (ch == '"')
            {
                var tokenLine = line;
                var tokenColumn = column;
                tokens.Add(ReadString(text, ref index, ref line, ref column, tokenLine, tokenColumn));
                continue;
            }

            if (char.IsDigit(ch))
            {
                tokens.Add(ReadNumber(text, ref index, ref line, ref column));
                continue;
            }

            if (char.IsLetter(ch) || ch == '_')
            {
                tokens.Add(ReadIdentifier(text, ref index, ref line, ref column));
                continue;
            }

            var symbolLine = line;
            var symbolColumn = column;
            if (index + 1 < text.Length)
            {
                var two = text.Substring(index, 2);
                if (two is "==" or "!=" or ">=" or "<=" or "=>")
                {
                    Advance(text, ref index, ref line, ref column);
                    Advance(text, ref index, ref line, ref column);
                    tokens.Add(new DslToken(DslTokenKind.Symbol, two, two, symbolLine, symbolColumn));
                    continue;
                }
            }

            if ("(){}[],:;=><+-*/%".Contains(ch))
            {
                Advance(text, ref index, ref line, ref column);
                tokens.Add(new DslToken(DslTokenKind.Symbol, ch.ToString(), ch.ToString(), symbolLine, symbolColumn));
                continue;
            }

            throw new AuthoringDslException(
                Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
                $"Unexpected character '{ch}'.",
                line,
                column);
        }

        tokens.Add(new DslToken(DslTokenKind.EndOfFile, string.Empty, null, line, column));
        return tokens;
    }

    private static void Advance(string text, ref int index, ref int line, ref int column)
    {
        if (text[index] == '\n')
        {
            line++;
            column = 1;
        }
        else
        {
            column++;
        }

        index++;
    }

    private static DslToken ReadIdentifier(string text, ref int index, ref int line, ref int column)
    {
        var tokenLine = line;
        var tokenColumn = column;
        var start = index;
        while (index < text.Length)
        {
            var ch = text[index];
            if (char.IsLetterOrDigit(ch) || ch is '_' or '.')
            {
                Advance(text, ref index, ref line, ref column);
                continue;
            }

            // Allow hyphen inside rule/parameter identifiers (e.g. R-PREWASH-001),
            // while spaced arithmetic (A - B) remains a separate minus symbol.
            if (ch == '-' &&
                index + 1 < text.Length &&
                char.IsLetterOrDigit(text[index + 1]))
            {
                Advance(text, ref index, ref line, ref column);
                continue;
            }

            break;
        }

        var value = text[start..index];
        return new DslToken(DslTokenKind.Identifier, value, value, tokenLine, tokenColumn);
    }

    private static DslToken ReadNumber(string text, ref int index, ref int line, ref int column)
    {
        var tokenLine = line;
        var tokenColumn = column;
        var start = index;
        while (index < text.Length && char.IsDigit(text[index]))
            Advance(text, ref index, ref line, ref column);

        var isDecimal = false;
        if (index < text.Length && text[index] == '.' &&
            index + 1 < text.Length && char.IsDigit(text[index + 1]))
        {
            isDecimal = true;
            Advance(text, ref index, ref line, ref column);
            while (index < text.Length && char.IsDigit(text[index]))
                Advance(text, ref index, ref line, ref column);
        }

        var raw = text[start..index];
        if (!isDecimal && long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var longValue))
            return new DslToken(DslTokenKind.Number, raw, longValue, tokenLine, tokenColumn);

        if (decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out var decimalValue))
            return new DslToken(DslTokenKind.Number, raw, decimalValue, tokenLine, tokenColumn);

        throw new AuthoringDslException(
            Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
            $"Invalid number literal '{raw}'.",
            tokenLine,
            tokenColumn);
    }

    private static DslToken ReadString(
        string text,
        ref int index,
        ref int line,
        ref int column,
        int tokenLine,
        int tokenColumn)
    {
        Advance(text, ref index, ref line, ref column); // opening quote
        var builder = new StringBuilder();
        while (index < text.Length)
        {
            var ch = text[index];
            if (ch == '"')
            {
                Advance(text, ref index, ref line, ref column);
                var value = builder.ToString();
                return new DslToken(DslTokenKind.String, value, value, tokenLine, tokenColumn);
            }

            if (ch == '\\')
            {
                Advance(text, ref index, ref line, ref column);
                if (index >= text.Length)
                    break;

                var escaped = text[index];
                Advance(text, ref index, ref line, ref column);
                switch (escaped)
                {
                    case '"': builder.Append('"'); break;
                    case '\\': builder.Append('\\'); break;
                    case 'n': builder.Append('\n'); break;
                    case 'r': builder.Append('\r'); break;
                    case 't': builder.Append('\t'); break;
                    case 'u':
                        if (index + 4 > text.Length)
                        {
                            throw new AuthoringDslException(
                                Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
                                "Invalid unicode escape sequence.",
                                line,
                                column);
                        }

                        var hex = text.Substring(index, 4);
                        if (!int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var codePoint))
                        {
                            throw new AuthoringDslException(
                                Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
                                "Invalid unicode escape sequence.",
                                line,
                                column);
                        }

                        builder.Append((char)codePoint);
                        for (var i = 0; i < 4; i++)
                            Advance(text, ref index, ref line, ref column);
                        break;
                    default:
                        builder.Append(escaped);
                        break;
                }

                continue;
            }

            if (ch == '\n')
            {
                // Allow escaped/newline inside strings? Reject raw newlines for predictable diagnostics.
                throw new AuthoringDslException(
                    Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
                    "Unterminated string literal.",
                    tokenLine,
                    tokenColumn);
            }

            builder.Append(ch);
            Advance(text, ref index, ref line, ref column);
        }

        throw new AuthoringDslException(
            Contracts.RuleAuthoringDiagnosticCodes.DslSyntax,
            "Unterminated string literal.",
            tokenLine,
            tokenColumn);
    }
}

using OdmNx.Host.Authoring.Contracts;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Authoring.Dsl;

internal static class DslCompiler
{
    public static RuleSetSnapshot? Compile(
        string? sourceText,
        string? templateText,
        List<RuleAuthoringDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.DslSyntax,
                RuleAuthoringDiagnosticSeverity.Error,
                "DSL source text must not be empty.",
                RuleAuthoringFormat.Dsl));
            return null;
        }

        var combined = string.IsNullOrWhiteSpace(templateText)
            ? sourceText
            : templateText.TrimEnd() + Environment.NewLine + sourceText;

        try
        {
            var tokens = DslLexer.Tokenize(combined);
            return DslParser.Parse(tokens);
        }
        catch (AuthoringDslException ex)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                ex.Code,
                RuleAuthoringDiagnosticSeverity.Error,
                ex.Message,
                RuleAuthoringFormat.Dsl,
                ex.Line,
                ex.Column));
            return null;
        }
    }
}

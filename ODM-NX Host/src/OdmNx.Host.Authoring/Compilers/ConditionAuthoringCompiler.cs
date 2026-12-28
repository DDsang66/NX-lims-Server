using System.Text.Json;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Dsl;
using OdmNx.Host.Authoring.Serialization;
using OdmNx.ParamEngine.Core.Explanation;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Authoring.Compilers;

/// <summary>
/// 条件编写编译入口：把 DSL / 条件 AST JSON 统一编译为 Core ConditionNode 规范 JSON。
/// 供需求组激活条件与适用性策略条件复用同一条件语言。
/// </summary>
public interface IConditionAuthoringCompiler
{
    /// <summary>编译条件源；不落库。</summary>
    ConditionAuthoringResult Compile(ConditionAuthoringRequest request);
}

/// <summary>条件编译器的默认实现。</summary>
public sealed class ConditionAuthoringCompiler : IConditionAuthoringCompiler
{
    /// <inheritdoc />
    public ConditionAuthoringResult Compile(ConditionAuthoringRequest request)
    {
        if (request is null)
        {
            return Invalid(
                RuleAuthoringFormat.Dsl,
                new RuleAuthoringDiagnostic(
                    RuleAuthoringDiagnosticCodes.DslSyntax,
                    RuleAuthoringDiagnosticSeverity.Error,
                    "Condition authoring request is required.",
                    RuleAuthoringFormat.Dsl));
        }

        if (string.IsNullOrWhiteSpace(request.SourceText))
        {
            return Invalid(
                request.Format,
                new RuleAuthoringDiagnostic(
                    request.Format == RuleAuthoringFormat.Dsl
                        ? RuleAuthoringDiagnosticCodes.DslSyntax
                        : RuleAuthoringDiagnosticCodes.JsonSyntax,
                    RuleAuthoringDiagnosticSeverity.Error,
                    "Condition source text must not be empty.",
                    request.Format));
        }

        ConditionNode? condition;
        var diagnostics = new List<RuleAuthoringDiagnostic>();
        switch (request.Format)
        {
            case RuleAuthoringFormat.Dsl:
                condition = CompileDsl(request.SourceText, diagnostics);
                break;

            case RuleAuthoringFormat.CanonicalJson:
            case RuleAuthoringFormat.StructuredDtoJson:
                condition = CompileJson(request.SourceText, request.Format, diagnostics);
                break;

            default:
                diagnostics.Add(new RuleAuthoringDiagnostic(
                    RuleAuthoringDiagnosticCodes.FormatUnsupported,
                    RuleAuthoringDiagnosticSeverity.Error,
                    $"Condition source format '{request.Format}' is not supported.",
                    request.Format));
                condition = null;
                break;
        }

        if (diagnostics.Any(item => item.Severity == RuleAuthoringDiagnosticSeverity.Error) || condition is null)
            return Invalid(request.Format, diagnostics.ToArray());

        return new ConditionAuthoringResult
        {
            IsValid = true,
            ConditionJson = JsonSerializer.Serialize(condition, RuleAuthoringJson.Options),
            Description = ExpressionDescriber.Describe(condition),
            Diagnostics = diagnostics
        };
    }

    private static ConditionNode? CompileDsl(string sourceText, List<RuleAuthoringDiagnostic> diagnostics)
    {
        try
        {
            var tokens = DslLexer.Tokenize(sourceText);
            return DslParser.ParseCondition(tokens);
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

    private static ConditionNode? CompileJson(
        string sourceText,
        RuleAuthoringFormat format,
        List<RuleAuthoringDiagnostic> diagnostics)
    {
        try
        {
            var condition = JsonSerializer.Deserialize<ConditionNode>(sourceText, RuleAuthoringJson.Options);
            if (condition is null)
            {
                diagnostics.Add(new RuleAuthoringDiagnostic(
                    RuleAuthoringDiagnosticCodes.JsonSyntax,
                    RuleAuthoringDiagnosticSeverity.Error,
                    "Condition JSON deserialized to null.",
                    format));
            }

            return condition;
        }
        catch (JsonException ex)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.JsonSyntax,
                RuleAuthoringDiagnosticSeverity.Error,
                $"Invalid condition JSON: {ex.Message}",
                format));
            return null;
        }
        catch (NotSupportedException ex)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.JsonSyntax,
                RuleAuthoringDiagnosticSeverity.Error,
                $"Unsupported condition JSON: {ex.Message}",
                format));
            return null;
        }
    }

    private static ConditionAuthoringResult Invalid(
        RuleAuthoringFormat format,
        params RuleAuthoringDiagnostic[] diagnostics)
    {
        if (diagnostics.Length == 0)
        {
            diagnostics = new[]
            {
                new RuleAuthoringDiagnostic(
                    RuleAuthoringDiagnosticCodes.DslSyntax,
                    RuleAuthoringDiagnosticSeverity.Error,
                    "Condition compilation failed.",
                    format)
            };
        }

        return new ConditionAuthoringResult
        {
            IsValid = false,
            Diagnostics = diagnostics
        };
    }
}

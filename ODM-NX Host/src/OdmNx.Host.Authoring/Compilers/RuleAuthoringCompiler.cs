using System.Text.Json;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Dsl;
using OdmNx.Host.Authoring.Dto;
using OdmNx.Host.Authoring.Serialization;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Explanation;
using OdmNx.ParamEngine.Core.Validation;

namespace OdmNx.Host.Authoring.Compilers;

/// <summary>规则编写编译入口：将三种来源编译为 Core RuleSetSnapshot 并完成静态校验。</summary>
public interface IRuleAuthoringCompiler
{
    /// <summary>编译并校验规则编写源；不落库。</summary>
    RuleAuthoringCompilationResult Compile(RuleAuthoringSource source);
}

/// <summary>
/// 规则编写编译器实现：支持 CanonicalJson / StructuredDtoJson / Dsl。
/// </summary>
public sealed class RuleAuthoringCompiler : IRuleAuthoringCompiler
{
    private readonly RuleSetValidator _validator;

    /// <summary>可注入自定义校验器选项；默认使用 Core 默认校验器。</summary>
    public RuleAuthoringCompiler(RuleSetValidator? validator = null)
    {
        _validator = validator ?? RuleSetValidator.Default;
    }

    /// <inheritdoc />
    public RuleAuthoringCompilationResult Compile(RuleAuthoringSource source)
    {
        if (source is null)
        {
            return Invalid(
                RuleAuthoringFormat.CanonicalJson,
                new RuleAuthoringDiagnostic(
                    RuleAuthoringDiagnosticCodes.FormatUnsupported,
                    RuleAuthoringDiagnosticSeverity.Error,
                    "Authoring source is required.",
                    RuleAuthoringFormat.CanonicalJson));
        }

        var diagnostics = new List<RuleAuthoringDiagnostic>();
        var snapshot = CompileToSnapshot(source, diagnostics);
        if (snapshot is null)
            return Invalid(source.Format, diagnostics.ToArray());

        var validation = _validator.Validate(snapshot);
        foreach (var issue in validation.Issues)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                issue.Code,
                RuleAuthoringDiagnosticSeverity.Error,
                issue.Message,
                source.Format,
                Path: issue.Path,
                RuleId: issue.RuleId));
        }

        if (diagnostics.Any(diagnostic => diagnostic.Severity == RuleAuthoringDiagnosticSeverity.Error))
            return Invalid(source.Format, diagnostics.ToArray());

        var canonicalJson = RuleAuthoringJson.SerializeCanonical(snapshot);
        var hash = RuleAuthoringJson.ComputeContentHash(canonicalJson);
        return new RuleAuthoringCompilationResult
        {
            IsValid = true,
            Snapshot = snapshot,
            CanonicalJson = canonicalJson,
            ContentHash = hash,
            Diagnostics = diagnostics,
            Descriptions = BuildDescriptions(snapshot)
        };
    }

    private static RuleSetSnapshot? CompileToSnapshot(
        RuleAuthoringSource source,
        List<RuleAuthoringDiagnostic> diagnostics)
    {
        switch (source.Format)
        {
            case RuleAuthoringFormat.CanonicalJson:
                return CompileCanonicalJson(source, diagnostics);

            case RuleAuthoringFormat.StructuredDtoJson:
                return CompileStructuredDto(source, diagnostics);

            case RuleAuthoringFormat.Dsl:
                return DslCompiler.Compile(source.SourceText, source.TemplateText, diagnostics);

            default:
                diagnostics.Add(new RuleAuthoringDiagnostic(
                    RuleAuthoringDiagnosticCodes.FormatUnsupported,
                    RuleAuthoringDiagnosticSeverity.Error,
                    $"Authoring source format '{source.Format}' is not supported for compilation.",
                    source.Format));
                return null;
        }
    }

    private static RuleSetSnapshot? CompileCanonicalJson(
        RuleAuthoringSource source,
        List<RuleAuthoringDiagnostic> diagnostics)
    {
        if (!RuleAuthoringJson.TryDeserializeSnapshot(source.SourceText, out var snapshot, out var error))
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.JsonSyntax,
                RuleAuthoringDiagnosticSeverity.Error,
                error ?? "Invalid rule set JSON.",
                RuleAuthoringFormat.CanonicalJson));
            return null;
        }

        return snapshot;
    }

    private static RuleSetSnapshot? CompileStructuredDto(
        RuleAuthoringSource source,
        List<RuleAuthoringDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(source.SourceText))
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.DtoInvalid,
                RuleAuthoringDiagnosticSeverity.Error,
                "Structured DTO JSON must not be empty.",
                RuleAuthoringFormat.StructuredDtoJson));
            return null;
        }

        RuleSetAuthoringModel? model;
        try
        {
            model = JsonSerializer.Deserialize<RuleSetAuthoringModel>(source.SourceText, RuleAuthoringJson.Options);
        }
        catch (JsonException ex)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.DtoInvalid,
                RuleAuthoringDiagnosticSeverity.Error,
                $"Invalid structured DTO JSON: {ex.Message}",
                RuleAuthoringFormat.StructuredDtoJson));
            return null;
        }
        catch (NotSupportedException ex)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.DtoInvalid,
                RuleAuthoringDiagnosticSeverity.Error,
                $"Unsupported structured DTO JSON: {ex.Message}",
                RuleAuthoringFormat.StructuredDtoJson));
            return null;
        }

        if (model is null)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.DtoInvalid,
                RuleAuthoringDiagnosticSeverity.Error,
                "Structured DTO JSON deserialized to null.",
                RuleAuthoringFormat.StructuredDtoJson));
            return null;
        }

        try
        {
            return model.ToSnapshot();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            diagnostics.Add(new RuleAuthoringDiagnostic(
                RuleAuthoringDiagnosticCodes.DtoInvalid,
                RuleAuthoringDiagnosticSeverity.Error,
                $"Invalid structured DTO model: {ex.Message}",
                RuleAuthoringFormat.StructuredDtoJson));
            return null;
        }
    }

    private static IReadOnlyList<RuleDescriptionItem> BuildDescriptions(RuleSetSnapshot snapshot)
    {
        return snapshot.Rules.Select(rule => new RuleDescriptionItem(
                rule.RuleId,
                ExpressionDescriber.Describe(rule.Condition),
                rule.Actions.Select(action => new RuleActionDescription(
                        action.TargetParameter,
                        ExpressionDescriber.Describe(action.Value),
                        action.IsRequired))
                    .ToArray()))
            .ToArray();
    }

    private static RuleAuthoringCompilationResult Invalid(
        RuleAuthoringFormat format,
        params RuleAuthoringDiagnostic[] diagnostics)
        => new()
        {
            IsValid = false,
            Diagnostics = diagnostics ?? Array.Empty<RuleAuthoringDiagnostic>()
        };
}

using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Preview;
using OdmNx.Host.Domain.Aggregates.Authoring;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 规则编写应用服务：负责把 Authoring 编译结果落地为 RuleSetPublication 草稿 + 可编辑源文档，
/// 并协调草稿回显、源更新与 Dry-run 预览。运行时只消费 RuleSetPublication 中的规范 AST JSON。
/// </summary>
public sealed class RuleAuthoringApplicationService : IRuleAuthoringApplicationService
{
    private readonly IRuleSetPublicationRepository _publications;
    private readonly IRuleSetAuthoringDocumentRepository _documents;
    private readonly IRuleAuthoringCompiler _compiler;
    private readonly IRuleAuthoringPreviewRunner _previewRunner;
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly IUnitOfWork _unitOfWork;

    /// <summary>注入发布仓储、源文档仓储、Authoring 编译器/预览器、参数定义仓储与工作单元。</summary>
    public RuleAuthoringApplicationService(
        IRuleSetPublicationRepository publications,
        IRuleSetAuthoringDocumentRepository documents,
        IRuleAuthoringCompiler compiler,
        IRuleAuthoringPreviewRunner previewRunner,
        IParamDefinitionRepository paramDefinitions,
        IUnitOfWork unitOfWork)
    {
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _documents = documents ?? throw new ArgumentNullException(nameof(documents));
        _compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
        _previewRunner = previewRunner ?? throw new ArgumentNullException(nameof(previewRunner));
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
    }

    /// <inheritdoc />
    public async Task<Result<RuleAuthoringDraftDto>> CreateDraftAsync(
        CreateRuleAuthoringDraftCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return FailDraft(HostErrorCodes.InvalidRequest, "Create draft command is required.");
        if (!Enum.IsDefined(command.Format))
            return FailDraft(HostErrorCodes.InvalidRequest, $"Authoring source format '{command.Format}' is invalid.");

        try
        {
            var source = ToSource(
                command.Format,
                command.SourceText,
                command.TemplateText,
                command.SourceSchemaVersion);
            var compilation = _compiler.Compile(source);
            if (!compilation.IsValid || compilation.CanonicalJson is null)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule authoring compilation failed.",
                    FormatDiagnostics(compilation.Diagnostics));
            }

            var semanticErrors = await ValidateTargetParametersAsync(compilation.Snapshot!, cancellationToken);
            if (semanticErrors.Count > 0)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule authoring semantic validation failed.",
                    semanticErrors);
            }

            var publication = RuleSetPublication.Create(
                command.ScopeType,
                command.ScopeKey,
                command.Version,
                command.SchemaVersion,
                compilation.CanonicalJson);
            var consistencyErrors = CoreRuleSetJson.ValidateRuleSet(
                publication.Version,
                publication.SchemaVersion,
                compilation.CanonicalJson);
            if (consistencyErrors.Count > 0)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule set validation failed.",
                    consistencyErrors);
            }

            if (await _publications.ExistsReferenceAsync(publication.Reference, cancellationToken))
            {
                return FailDraft(
                    HostErrorCodes.AlreadyExists,
                    $"Rule set publication '{publication.Reference}' already exists.");
            }

            var document = RuleSetAuthoringDocument.Create(
                publication.Id,
                command.Format,
                source.SourceText,
                source.TemplateText,
                source.SourceSchemaVersion,
                source.CompilerVersion);

            await _publications.AddAsync(publication, cancellationToken);
            await _documents.AddAsync(document, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RuleAuthoringDraftDto>.Ok(ToDraftDto(publication, document, compilation));
        }
        catch (DomainException ex)
        {
            return FromDomainException<RuleAuthoringDraftDto>(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<RuleAuthoringDraftDto>> UpdateSourceAsync(
        UpdateRuleAuthoringSourceCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return FailDraft(HostErrorCodes.InvalidRequest, "Update source command is required.");
        if (!Enum.IsDefined(command.Format))
            return FailDraft(HostErrorCodes.InvalidRequest, $"Authoring source format '{command.Format}' is invalid.");

        try
        {
            var publication = await _publications.GetByIdAsync(command.PublicationId, cancellationToken);
            if (publication is null)
                return FailDraft(HostErrorCodes.NotFound, $"Rule set publication '{command.PublicationId}' was not found.");
            if (publication.Status != RuleSetPublicationStatus.Draft)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    $"Rule set publication '{publication.Reference}' is not draft and cannot be modified.",
                    new[] { "RULESET_NOT_DRAFT" });
            }

            var source = ToSource(
                command.Format,
                command.SourceText,
                command.TemplateText,
                command.SourceSchemaVersion);
            var compilation = _compiler.Compile(source);
            if (!compilation.IsValid || compilation.CanonicalJson is null)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule authoring compilation failed.",
                    FormatDiagnostics(compilation.Diagnostics));
            }

            var semanticErrors = await ValidateTargetParametersAsync(compilation.Snapshot!, cancellationToken);
            if (semanticErrors.Count > 0)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule authoring semantic validation failed.",
                    semanticErrors);
            }

            var consistencyErrors = CoreRuleSetJson.ValidateRuleSet(
                publication.Version,
                publication.SchemaVersion,
                compilation.CanonicalJson);
            if (consistencyErrors.Count > 0)
            {
                return Result<RuleAuthoringDraftDto>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    "Rule set validation failed.",
                    consistencyErrors);
            }

            publication.UpdateDraftContent(compilation.CanonicalJson);
            _publications.Update(publication);

            var document = await _documents.GetByPublicationIdAsync(publication.Id, cancellationToken);
            if (document is null)
            {
                document = RuleSetAuthoringDocument.Create(
                    publication.Id,
                    command.Format,
                    source.SourceText,
                    source.TemplateText,
                    source.SourceSchemaVersion,
                    source.CompilerVersion);
                await _documents.AddAsync(document, cancellationToken);
            }
            else
            {
                document.UpdateSource(
                    command.Format,
                    source.SourceText,
                    source.TemplateText,
                    source.SourceSchemaVersion,
                    source.CompilerVersion);
                _documents.Update(document);
            }

            await _unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<RuleAuthoringDraftDto>.Ok(ToDraftDto(publication, document, compilation));
        }
        catch (DomainException ex)
        {
            return FromDomainException<RuleAuthoringDraftDto>(ex);
        }
    }

    /// <inheritdoc />
    public async Task<Result<RuleAuthoringEditDto>> GetForEditAsync(
        Guid publicationId,
        CancellationToken cancellationToken = default)
    {
        var publication = await _publications.GetByIdAsync(publicationId, cancellationToken);
        if (publication is null)
        {
            return Result<RuleAuthoringEditDto>.Fail(
                HostErrorCodes.NotFound,
                $"Rule set publication '{publicationId}' was not found.");
        }

        var document = await _documents.GetByPublicationIdAsync(publicationId, cancellationToken);
        if (document is null)
        {
            return Result<RuleAuthoringEditDto>.Fail(
                HostErrorCodes.NotFound,
                $"Authoring source document for publication '{publicationId}' was not found.");
        }

        return Result<RuleAuthoringEditDto>.Ok(
            new RuleAuthoringEditDto(ToPublicationDto(publication), ToSourceDto(document)));
    }

    /// <inheritdoc />
    public async Task<Result<RuleAuthoringPreviewDto>> PreviewAsync(
        PreviewRuleAuthoringCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
        {
            return Result<RuleAuthoringPreviewDto>.Fail(
                HostErrorCodes.InvalidRequest,
                "Preview command is required.");
        }

        if (!Enum.IsDefined(command.Format))
        {
            return Result<RuleAuthoringPreviewDto>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Authoring source format '{command.Format}' is invalid.");
        }

        var source = ToSource(
            command.Format,
            command.SourceText,
            command.TemplateText,
            command.SourceSchemaVersion);
        var preview = await _previewRunner.PreviewAsync(
            new RuleAuthoringPreviewRequest
            {
                Source = source,
                Conditions = command.Conditions ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
                TraceLevel = command.TraceLevel
            },
            cancellationToken);

        if (!preview.Compilation.IsValid || preview.Compilation.Snapshot is null)
        {
            return Result<RuleAuthoringPreviewDto>.Fail(
                HostErrorCodes.DomainRuleViolation,
                "Rule authoring compilation failed.",
                FormatDiagnostics(preview.Compilation.Diagnostics));
        }

        var semanticErrors = await ValidateTargetParametersAsync(preview.Compilation.Snapshot, cancellationToken);
        if (semanticErrors.Count > 0)
        {
            return Result<RuleAuthoringPreviewDto>.Fail(
                HostErrorCodes.DomainRuleViolation,
                "Rule authoring semantic validation failed.",
                semanticErrors);
        }

        return Result<RuleAuthoringPreviewDto>.Ok(new RuleAuthoringPreviewDto(
            preview.Compilation.IsValid,
            preview.Compilation.CanonicalJson,
            preview.Compilation.ContentHash,
            preview.Parameters,
            preview.RuleTraces,
            MapDiagnostics(preview.Diagnostics),
            MapDescriptions(preview.Compilation.Descriptions)));
    }

    private async Task<IReadOnlyList<string>> ValidateTargetParametersAsync(
        RuleSetSnapshot snapshot,
        CancellationToken cancellationToken)
    {
        var issues = new List<string>();
        var definitions = new Dictionary<string, ParamDefinition?>(StringComparer.OrdinalIgnoreCase);

        foreach (var rule in snapshot.Rules)
        {
            foreach (var action in rule.Actions)
            {
                var target = action.TargetParameter?.Trim();
                if (string.IsNullOrWhiteSpace(target))
                    continue;

                // 能力提供者选择保留控制键属于宿主内部路由信号，不是业务参数定义。
                if (target.StartsWith(HostCapabilityControlOutputs.ProviderPrefix, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!definitions.TryGetValue(target, out var definition))
                {
                    definition = await _paramDefinitions.GetByNameAsync(target, cancellationToken);
                    definitions[target] = definition;
                }

                if (definition is null)
                {
                    issues.Add(
                        $"[{HostParameterValidationReasonCodes.DefinitionNotFound}] Rule '{rule.RuleId}' target parameter '{target}' has no ParamDefinition.");
                }
                else if (definition.Status != ParamDefinitionStatus.Active)
                {
                    issues.Add(
                        $"[{HostParameterValidationReasonCodes.DefinitionInactive}] Rule '{rule.RuleId}' target parameter '{target}' points to ParamDefinition '{target}' with status {definition.Status}.");
                }
            }
        }

        return issues;
    }

    private static RuleAuthoringSource ToSource(
        AuthoringSourceFormat format,
        string sourceText,
        string? templateText,
        string? sourceSchemaVersion)
        => new()
        {
            Format = ToAuthoringFormat(format),
            SourceText = sourceText ?? string.Empty,
            TemplateText = templateText,
            SourceSchemaVersion = string.IsNullOrWhiteSpace(sourceSchemaVersion) ? "1.0" : sourceSchemaVersion.Trim(),
            CompilerVersion = RuleAuthoringVersion.Current
        };

    private static RuleAuthoringFormat ToAuthoringFormat(AuthoringSourceFormat format)
        => format switch
        {
            AuthoringSourceFormat.CanonicalJson => RuleAuthoringFormat.CanonicalJson,
            AuthoringSourceFormat.StructuredDtoJson => RuleAuthoringFormat.StructuredDtoJson,
            AuthoringSourceFormat.Dsl => RuleAuthoringFormat.Dsl,
            AuthoringSourceFormat.LegacyImported => RuleAuthoringFormat.LegacyImported,
            _ => throw new DomainException($"Authoring format '{format}' is invalid.", "AUTHORING_DOCUMENT_FORMAT_INVALID")
        };

    private static RuleAuthoringDraftDto ToDraftDto(
        RuleSetPublication publication,
        RuleSetAuthoringDocument document,
        RuleAuthoringCompilationResult compilation)
        => new(
            ToPublicationDto(publication),
            ToSourceDto(document),
            MapDiagnostics(compilation.Diagnostics),
            MapDescriptions(compilation.Descriptions));

    private static RuleAuthoringSourceDto ToSourceDto(RuleSetAuthoringDocument document)
        => new(
            document.Format,
            document.SourceText,
            document.TemplateText,
            document.SourceSchemaVersion,
            document.CompilerVersion);

    private static IReadOnlyList<RuleAuthoringDiagnosticDto> MapDiagnostics(
        IEnumerable<RuleAuthoringDiagnostic> diagnostics)
        => diagnostics.Select(diagnostic => new RuleAuthoringDiagnosticDto(
                diagnostic.Code,
                diagnostic.Severity.ToString(),
                diagnostic.Message,
                diagnostic.Line,
                diagnostic.Column,
                diagnostic.Path,
                diagnostic.RuleId))
            .ToArray();

    private static IReadOnlyList<RuleDescriptionDto> MapDescriptions(
        IEnumerable<RuleDescriptionItem> descriptions)
        => descriptions.Select(item => new RuleDescriptionDto(
                item.RuleId,
                item.ConditionDescription,
                item.Actions.Select(action => new RuleActionDescriptionDto(
                        action.TargetParameter,
                        action.ValueDescription,
                        action.IsRequired))
                    .ToArray()))
            .ToArray();

    private static IReadOnlyList<string> FormatDiagnostics(IEnumerable<RuleAuthoringDiagnostic> diagnostics)
        => diagnostics
            .Where(diagnostic => diagnostic.Severity == RuleAuthoringDiagnosticSeverity.Error)
            .Select(diagnostic =>
                $"[{diagnostic.Code}] {diagnostic.Message}" +
                (diagnostic.Line is null ? string.Empty : $" (line {diagnostic.Line}, column {diagnostic.Column})"))
            .ToArray();

    private static RuleSetPublicationDto ToPublicationDto(RuleSetPublication entity)
        => new(
            entity.Id,
            entity.Reference,
            entity.ScopeType,
            entity.ScopeKey,
            entity.Version,
            entity.SchemaVersion,
            entity.ContentHash,
            entity.Status,
            entity.PublishedAtUtc,
            entity.PublishedBy,
            entity.ActivatedAtUtc,
            entity.ActivatedBy,
            entity.CreatedAtUtc,
            entity.UpdatedAtUtc);

    private static Result<RuleAuthoringDraftDto> FailDraft(string code, string message)
        => Result<RuleAuthoringDraftDto>.Fail(code, message);

    private static Result<T> FromDomainException<T>(DomainException exception)
        => Result<T>.Fail(
            HostErrorCodes.DomainRuleViolation,
            exception.Message,
            exception.Code is null ? null : new[] { exception.Code });
}

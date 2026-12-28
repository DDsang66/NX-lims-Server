using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using HostContracts = OdmNx.Host.Application.Contracts;
using HostEnums = OdmNx.Host.Domain.Enums;
using HostInterfaces = OdmNx.Host.Application.Interfaces;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Configuration
{
    /// <summary>
    /// 旧 Web Shell 的 Host 规则配置 Adapter：
    /// 旧侧 DTO → Host Authoring / Publication 命令；仅支持 Host 原生规则源（DSL / 规范 JSON / 结构化 DTO）。
    /// </summary>
    internal sealed class OdmNxRuleConfigAdapter : IOdmNxRuleConfigPort
    {
        private readonly HostInterfaces.IRuleAuthoringApplicationService _authoring;
        private readonly HostInterfaces.IRuleSetPublicationService _publications;
        private readonly HostInterfaces.IConditionAuthoringApplicationService _conditions;

        public OdmNxRuleConfigAdapter(
            HostInterfaces.IRuleAuthoringApplicationService authoring,
            HostInterfaces.IRuleSetPublicationService publications,
            HostInterfaces.IConditionAuthoringApplicationService conditions)
        {
            _authoring = authoring ?? throw new ArgumentNullException(nameof(authoring));
            _publications = publications ?? throw new ArgumentNullException(nameof(publications));
            _conditions = conditions ?? throw new ArgumentNullException(nameof(conditions));
        }

        public async Task<OldShare.Result<OdmNxRulePreviewView>> PreviewAsync(
            OdmNxRulePreviewRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxRulePreviewView>("Rule preview request is required.");
            if (!TryParseSourceFormat(request.Format, out var format))
                return InvalidFormat<OdmNxRulePreviewView>(request.Format);

            var result = await _authoring.PreviewAsync(
                new HostContracts.PreviewRuleAuthoringCommand(
                    format,
                    request.SourceText,
                    request.TemplateText,
                    request.Conditions,
                    SourceSchemaVersion: request.SourceSchemaVersion),
                ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRulePreviewView>(result.Error!);

            var preview = result.Value!;
            return OldShare.Result<OdmNxRulePreviewView>.Ok(new OdmNxRulePreviewView(
                preview.IsValid,
                preview.CanonicalJson,
                preview.ContentHash,
                preview.Parameters,
                preview.RuleTraces.Select(trace => new OdmNxRuleMatchTraceView(
                    trace.RuleId,
                    trace.ParamName,
                    trace.Priority,
                    trace.ConditionResult.ToString(),
                    trace.Matched,
                    trace.AssignedParameters,
                    trace.Warnings,
                    trace.ReasonCode,
                    trace.Reason)).ToArray(),
                preview.Diagnostics.Select(MapDiagnostic).ToArray(),
                preview.Descriptions.Select(MapDescription).ToArray()));
        }

        public async Task<OldShare.Result<OdmNxRuleDraftView>> CreateDraftAsync(
            OdmNxCreateRuleDraftRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxRuleDraftView>("CreateRuleDraft request is required.");
            if (!TryParseEnum<HostEnums.RuleSetScopeType>(request.ScopeType, out var scopeType))
                return InvalidEnum<OdmNxRuleDraftView>("rule scope type", request.ScopeType);
            if (!TryParseSourceFormat(request.Format, out var format))
                return InvalidFormat<OdmNxRuleDraftView>(request.Format);

            var result = await _authoring.CreateDraftAsync(
                new HostContracts.CreateRuleAuthoringDraftCommand(
                    scopeType,
                    request.ScopeKey,
                    request.Version,
                    request.SchemaVersion,
                    format,
                    request.SourceText,
                    request.TemplateText,
                    request.SourceSchemaVersion),
                ct);
            return MapDraftResult(result);
        }

        public async Task<OldShare.Result<OdmNxRuleDraftView>> UpdateSourceAsync(
            OdmNxUpdateRuleDraftRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxRuleDraftView>("UpdateRuleDraft request is required.");
            if (!TryParseSourceFormat(request.Format, out var format))
                return InvalidFormat<OdmNxRuleDraftView>(request.Format);

            var result = await _authoring.UpdateSourceAsync(
                new HostContracts.UpdateRuleAuthoringSourceCommand(
                    request.PublicationId,
                    format,
                    request.SourceText,
                    request.TemplateText,
                    request.SourceSchemaVersion),
                ct);
            return MapDraftResult(result);
        }

        public async Task<OldShare.Result<OdmNxRuleEditView>> GetForEditAsync(
            Guid publicationId,
            CancellationToken ct = default)
        {
            var result = await _authoring.GetForEditAsync(publicationId, ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRuleEditView>(result.Error!);

            var edit = result.Value!;
            return OldShare.Result<OdmNxRuleEditView>.Ok(new OdmNxRuleEditView(
                MapPublication(edit.Publication),
                edit.Source.Format.ToString(),
                edit.Source.SourceText,
                edit.Source.TemplateText,
                edit.Source.SourceSchemaVersion,
                edit.Source.CompilerVersion));
        }

        public async Task<OldShare.Result<OdmNxRulePublicationView>> GetPublicationAsync(
            Guid publicationId,
            CancellationToken ct = default)
        {
            var result = await _publications.GetAsync(publicationId, ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRulePublicationView>(result.Error!);

            return OldShare.Result<OdmNxRulePublicationView>.Ok(MapPublication(result.Value!));
        }

        public async Task<OldShare.Result<OdmNxRulePublicationView>> PublishAsync(
            Guid publicationId,
            string? actor = null,
            CancellationToken ct = default)
        {
            var result = await _publications.PublishAsync(
                new HostContracts.RuleSetPublicationActionCommand(publicationId, actor),
                ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRulePublicationView>(result.Error!);

            return OldShare.Result<OdmNxRulePublicationView>.Ok(MapPublication(result.Value!));
        }

        public async Task<OldShare.Result<OdmNxRulePublicationView>> ActivateAsync(
            Guid publicationId,
            string? actor = null,
            CancellationToken ct = default)
        {
            var result = await _publications.ActivateAsync(
                new HostContracts.RuleSetPublicationActionCommand(publicationId, actor),
                ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRulePublicationView>(result.Error!);

            return OldShare.Result<OdmNxRulePublicationView>.Ok(MapPublication(result.Value!));
        }

        public async Task<OldShare.Result<OdmNxRulePublicationView>> ArchiveAsync(
            Guid publicationId,
            CancellationToken ct = default)
        {
            var result = await _publications.ArchiveAsync(publicationId, ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRulePublicationView>(result.Error!);

            return OldShare.Result<OdmNxRulePublicationView>.Ok(MapPublication(result.Value!));
        }

        public async Task<OldShare.Result<IReadOnlyList<OdmNxRulePublicationView>>> ListPublicationsAsync(
            string? scopeType = null,
            string? scopeKey = null,
            string? status = null,
            CancellationToken ct = default)
        {
            HostEnums.RuleSetScopeType? parsedScopeType = null;
            if (!string.IsNullOrWhiteSpace(scopeType))
            {
                if (!TryParseEnum<HostEnums.RuleSetScopeType>(scopeType, out var value))
                    return InvalidEnum<IReadOnlyList<OdmNxRulePublicationView>>("rule scope type", scopeType);
                parsedScopeType = value;
            }

            HostEnums.RuleSetPublicationStatus? parsedStatus = null;
            if (!string.IsNullOrWhiteSpace(status))
            {
                if (!TryParseEnum<HostEnums.RuleSetPublicationStatus>(status, out var value))
                    return InvalidEnum<IReadOnlyList<OdmNxRulePublicationView>>("publication status", status);
                parsedStatus = value;
            }

            var result = await _publications.ListAsync(parsedScopeType, scopeKey, parsedStatus, ct);
            if (result.IsFailure)
                return ToOldFailure<IReadOnlyList<OdmNxRulePublicationView>>(result.Error!);

            return OldShare.Result<IReadOnlyList<OdmNxRulePublicationView>>.Ok(
                result.Value!.Select(MapPublication).ToArray());
        }

        public async Task<OldShare.Result<OdmNxPagedResult<OdmNxRulePublicationView>>> SearchPublicationsAsync(
            OdmNxPublicationSearchQuery query,
            CancellationToken ct = default)
        {
            if (query is null)
                return InvalidRequest<OdmNxPagedResult<OdmNxRulePublicationView>>("Publication search query is required.");
            if (query.Page < 1 || query.PageSize < 1 || query.PageSize > 200)
                return InvalidRequest<OdmNxPagedResult<OdmNxRulePublicationView>>(
                    "Page must be >= 1 and pageSize must be between 1 and 200.");

            var listed = await ListPublicationsAsync(query.ScopeType, query.ScopeKey, query.Status, ct);
            if (listed.IsFailure)
            {
                return OldShare.Result<OdmNxPagedResult<OdmNxRulePublicationView>>.Fail(
                    listed.Error,
                    listed.ErrorCode,
                    listed.ErrorDetails);
            }

            IEnumerable<OdmNxRulePublicationView> items = listed.Value!;
            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                var keyword = query.Keyword.Trim();
                items = items.Where(item =>
                    $"{item.Id} {item.Reference} {item.ScopeType} {item.ScopeKey} {item.Version} {item.ContentHash} {item.PublishedBy} {item.ActivatedBy}"
                        .Contains(keyword, StringComparison.OrdinalIgnoreCase));
            }

            var filtered = items.ToArray();
            var totalPages = filtered.Length == 0
                ? 0
                : (int)Math.Ceiling(filtered.Length / (double)query.PageSize);
            var pageItems = filtered
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .ToArray();
            return OldShare.Result<OdmNxPagedResult<OdmNxRulePublicationView>>.Ok(
                new OdmNxPagedResult<OdmNxRulePublicationView>(
                    pageItems,
                    query.Page,
                    query.PageSize,
                    filtered.Length,
                    totalPages));
        }

        public async Task<OldShare.Result<IReadOnlyList<OdmNxRulePublicationView>>> ListCandidatePublicationsAsync(
            string? scopeType = null,
            string? scopeKey = null,
            string? keyword = null,
            CancellationToken ct = default)
        {
            HostEnums.RuleSetScopeType? parsedScopeType = null;
            if (!string.IsNullOrWhiteSpace(scopeType))
            {
                if (!TryParseEnum<HostEnums.RuleSetScopeType>(scopeType, out var value))
                    return InvalidEnum<IReadOnlyList<OdmNxRulePublicationView>>("rule scope type", scopeType);
                parsedScopeType = value;
            }

            var result = await _publications.ListAsync(parsedScopeType, scopeKey, null, ct);
            if (result.IsFailure)
                return ToOldFailure<IReadOnlyList<OdmNxRulePublicationView>>(result.Error!);

            IEnumerable<OdmNxRulePublicationView> items = result.Value!
                .Select(MapPublication)
                .Where(item =>
                    string.Equals(item.Status, "Published", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(item.Status, "Active", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var trimmed = keyword.Trim();
                items = items.Where(item =>
                    $"{item.Reference} {item.ScopeKey} {item.Version} {item.ContentHash}"
                        .Contains(trimmed, StringComparison.OrdinalIgnoreCase));
            }

            return OldShare.Result<IReadOnlyList<OdmNxRulePublicationView>>.Ok(items.ToArray());
        }

        private static OldShare.Result<OdmNxRuleDraftView> MapDraftResult(
            HostContracts.Result<HostContracts.RuleAuthoringDraftDto> result)
        {
            if (result.IsFailure)
                return ToOldFailure<OdmNxRuleDraftView>(result.Error!);

            var draft = result.Value!;
            return OldShare.Result<OdmNxRuleDraftView>.Ok(new OdmNxRuleDraftView(
                MapPublication(draft.Publication),
                draft.Source.Format.ToString(),
                draft.Source.SourceText,
                draft.Source.TemplateText,
                draft.Source.SourceSchemaVersion,
                draft.Source.CompilerVersion,
                draft.Diagnostics.Select(MapDiagnostic).ToArray(),
                draft.Descriptions.Select(MapDescription).ToArray()));
        }

        public async Task<OldShare.Result<OdmNxConditionCompileView>> CompileConditionAsync(
            OdmNxConditionCompileRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxConditionCompileView>("Condition compile request is required.");
            if (!TryParseSourceFormat(request.Format, out var format))
                return InvalidFormat<OdmNxConditionCompileView>(request.Format);

            var result = await _conditions.CompileAsync(
                new HostContracts.CompileConditionCommand(format, request.SourceText),
                ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxConditionCompileView>(result.Error!);

            var value = result.Value!;
            return OldShare.Result<OdmNxConditionCompileView>.Ok(new OdmNxConditionCompileView(
                value.IsValid,
                value.ConditionJson,
                value.Description,
                value.Diagnostics.Select(MapDiagnostic).ToArray()));
        }

        private static OdmNxRulePublicationView MapPublication(HostContracts.RuleSetPublicationDto dto)
            => new(
                dto.Id,
                dto.Reference,
                dto.ScopeType.ToString(),
                dto.ScopeKey,
                dto.Version,
                dto.SchemaVersion,
                dto.ContentHash,
                dto.Status.ToString(),
                dto.PublishedAtUtc,
                dto.PublishedBy,
                dto.ActivatedAtUtc,
                dto.ActivatedBy,
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxRuleDiagnosticView MapDiagnostic(HostContracts.RuleAuthoringDiagnosticDto dto)
            => new(dto.Code, dto.Severity, dto.Message, dto.Line, dto.Column, dto.Path, dto.RuleId);

        private static OdmNxRuleDescriptionView MapDescription(HostContracts.RuleDescriptionDto dto)
            => new(
                dto.RuleId,
                dto.ConditionDescription,
                dto.Actions.Select(action => new OdmNxRuleActionView(
                    action.TargetParameter,
                    action.ValueDescription,
                    action.IsRequired)).ToArray());

        private static OldShare.Result<T> ToOldFailure<T>(HostContracts.ApplicationError error)
            => OldShare.Result<T>.Fail(error.Message, error.Code, error.Details);

        private static OldShare.Result<T> InvalidRequest<T>(string message)
            => OldShare.Result<T>.Fail(message, HostContracts.HostErrorCodes.InvalidRequest);

        private static OldShare.Result<T> InvalidEnum<T>(string field, string? value)
            => OldShare.Result<T>.Fail(
                $"Unsupported {field} '{value}'.",
                HostContracts.HostErrorCodes.InvalidRequest);

        private static OldShare.Result<T> InvalidFormat<T>(string? value)
            => OldShare.Result<T>.Fail(
                $"Unsupported authoring source format '{value}'. Expected CanonicalJson, StructuredDtoJson or Dsl.",
                HostContracts.HostErrorCodes.InvalidRequest);

        private static bool TryParseEnum<TEnum>(string? raw, out TEnum value)
            where TEnum : struct, Enum
        {
            value = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            return Enum.TryParse(raw.Trim(), true, out value) && Enum.IsDefined(value);
        }

        private static bool TryParseSourceFormat(string? raw, out HostEnums.AuthoringSourceFormat format)
        {
            format = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            if (!Enum.TryParse(raw.Trim(), true, out format) || !Enum.IsDefined(format))
                return false;
            // 旧 ConditionPattern 转换已废弃：仅接受 Host 原生规则源格式。
            return format != HostEnums.AuthoringSourceFormat.LegacyImported;
        }
    }
}

using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using HostContracts = OdmNx.Host.Application.Contracts;
using HostInterfaces = OdmNx.Host.Application.Interfaces;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Configuration
{
    /// <summary>旧 Web Shell 配置检查 Adapter：引用反查。</summary>
    internal sealed class OdmNxConfigurationQueryAdapter : IOdmNxConfigurationQueryPort
    {
        private readonly HostInterfaces.IConfigurationReferenceQueryService _references;
        private readonly HostInterfaces.IConfigurationExportService _export;
        private readonly HostInterfaces.IParameterCatalogUsageService _parameterUsage;

        public OdmNxConfigurationQueryAdapter(
            HostInterfaces.IConfigurationReferenceQueryService references,
            HostInterfaces.IConfigurationExportService export,
            HostInterfaces.IParameterCatalogUsageService parameterUsage)
        {
            _references = references ?? throw new ArgumentNullException(nameof(references));
            _export = export ?? throw new ArgumentNullException(nameof(export));
            _parameterUsage = parameterUsage ?? throw new ArgumentNullException(nameof(parameterUsage));
        }

        public async Task<OldShare.Result<OdmNxReferenceUsageView>> FindReferencesAsync(
            OdmNxReferenceLookupRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return OldShare.Result<OdmNxReferenceUsageView>.Fail(
                    "Reference lookup request is required.",
                    HostContracts.HostErrorCodes.InvalidRequest);
            if (!Enum.TryParse<HostContracts.ConfigurationReferenceResourceType>(
                    request.ResourceType?.Trim(),
                    true,
                    out var resourceType) ||
                !Enum.IsDefined(resourceType))
            {
                return OldShare.Result<OdmNxReferenceUsageView>.Fail(
                    $"Unsupported reference resource type '{request.ResourceType}'. Expected Parameter, TestItem, Standard, StandardFamily, ProcedureProfile, Buyer, RuleSetPublication or RuleSetReference.",
                    HostContracts.HostErrorCodes.InvalidRequest);
            }

            var result = await _references.FindAsync(
                new HostContracts.FindConfigurationReferencesCommand(resourceType, request.Key),
                ct);
            if (result.IsFailure)
            {
                var error = result.Error!;
                return OldShare.Result<OdmNxReferenceUsageView>.Fail(error.Message, error.Code, error.Details);
            }

            var value = result.Value!;
            return OldShare.Result<OdmNxReferenceUsageView>.Ok(new OdmNxReferenceUsageView(
                value.ResourceType,
                value.ResourceKey,
                value.Usages.Select(edge => new OdmNxReferenceEdgeView(
                    edge.SourceType,
                    edge.SourceKey,
                    edge.Field,
                    edge.Detail)).ToArray()));
        }

        public async Task<OldShare.Result<OdmNxConfigurationExportView>> ExportConfigurationAsync(
            CancellationToken ct = default)
        {
            var result = await _export.ExportAsync(ct);
            if (result.IsFailure)
            {
                var error = result.Error!;
                return OldShare.Result<OdmNxConfigurationExportView>.Fail(error.Message, error.Code, error.Details);
            }

            var bundle = result.Value!;
            var json = HostContracts.ConfigurationExportJson.Serialize(bundle);
            return OldShare.Result<OdmNxConfigurationExportView>.Ok(
                new OdmNxConfigurationExportView(json, bundle.ExportedAtUtc));
        }

        public async Task<OldShare.Result<OdmNxParameterCatalogUsageView>> GetParameterCatalogUsageAsync(
            OdmNxParameterCatalogUsageQuery query,
            CancellationToken ct = default)
        {
            var result = await _parameterUsage.GetOverviewAsync(
                new HostContracts.ParameterCatalogUsageQuery(
                    query?.Keyword,
                    query?.Status,
                    query?.Role),
                ct);
            if (result.IsFailure)
            {
                var error = result.Error!;
                return OldShare.Result<OdmNxParameterCatalogUsageView>.Fail(
                    error.Message,
                    error.Code,
                    error.Details);
            }

            var value = result.Value!;
            var items = value.Items
                .Select(item => new OdmNxParameterCatalogEntryUsageView(
                    item.ParamName,
                    item.ValueType.ToString(),
                    item.Unit,
                    item.Precision,
                    item.DisplayName,
                    item.Description,
                    item.Status.ToString(),
                    item.Roles.Select(role => role.ToString()).ToArray(),
                    item.ProducedBy
                        .Select(reference => new OdmNxParameterUsageReferenceView(
                            reference.SourceType,
                            reference.SourceKey,
                            reference.Detail,
                            reference.Status))
                        .ToArray(),
                    item.ConsumedBy
                        .Select(reference => new OdmNxParameterUsageReferenceView(
                            reference.SourceType,
                            reference.SourceKey,
                            reference.Detail,
                            reference.Status))
                        .ToArray(),
                    item.RequiredBy
                        .Select(requirement => new OdmNxParameterRequirementReferenceView(
                            requirement.TestItemId,
                            requirement.GroupKey,
                            requirement.MissingPolicy,
                            requirement.IsRequired,
                            requirement.DefaultValue,
                            requirement.IsSealed,
                            requirement.IsEligibleAsCondition,
                            requirement.SourcePreference))
                        .ToArray()))
                .ToArray();

            return OldShare.Result<OdmNxParameterCatalogUsageView>.Ok(
                new OdmNxParameterCatalogUsageView(items, value.TotalCount));
        }
    }
}

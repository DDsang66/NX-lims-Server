using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using HostContracts = OdmNx.Host.Application.Contracts;
using HostExchange = OdmNx.Host.Application.Exchange;
using HostInterfaces = OdmNx.Host.Application.Interfaces;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Shadow
{
    /// <summary>旧 Web Shell 影子对比 Adapter：解析 Exchange 成功响应 JSON 并调用 Host 中性对比服务。</summary>
    internal sealed class OdmNxShadowComparisonAdapter : IOdmNxShadowComparisonPort
    {
        private readonly HostInterfaces.IShadowComparisonService _comparison;

        public OdmNxShadowComparisonAdapter(HostInterfaces.IShadowComparisonService comparison)
        {
            _comparison = comparison ?? throw new ArgumentNullException(nameof(comparison));
        }

        public async Task<OldShare.Result<OdmNxShadowComparisonReportView>> CompareAsync(
            OdmNxShadowComparisonRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return OldShare.Result<OdmNxShadowComparisonReportView>.Fail(
                    "Shadow comparison request is required.",
                    HostContracts.HostErrorCodes.InvalidRequest);

            var parsedResult = HostExchange.EvaluationExchangeJson.DeserializeSuccess(request.NewResultJson);
            if (parsedResult.IsFailure)
            {
                var error = parsedResult.Error!;
                return OldShare.Result<OdmNxShadowComparisonReportView>.Fail(
                    error.Message,
                    error.Code,
                    error.Details);
            }

            Dictionary<string, HostContracts.ShadowDifferenceCategory>? overrides = null;
            if (request.CategoryOverrides is not null && request.CategoryOverrides.Count > 0)
            {
                overrides = new Dictionary<string, HostContracts.ShadowDifferenceCategory>(
                    StringComparer.OrdinalIgnoreCase);
                foreach (var pair in request.CategoryOverrides)
                {
                    if (!Enum.TryParse<HostContracts.ShadowDifferenceCategory>(
                            pair.Value?.Trim(),
                            true,
                            out var category) ||
                        !Enum.IsDefined(category))
                    {
                        return OldShare.Result<OdmNxShadowComparisonReportView>.Fail(
                            $"Unsupported shadow difference category '{pair.Value}'. Expected LegacyBug, NewBug, SemanticsToConfirm or ExpectedDesignDifference.",
                            HostContracts.HostErrorCodes.InvalidRequest);
                    }

                    overrides[pair.Key] = category;
                }
            }

            var hostRequest = new HostContracts.ShadowComparisonRequest
            {
                ScenarioId = request.ScenarioId,
                LegacyParameters = request.LegacyParameters ??
                                   new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
                LegacySourceHints = request.LegacySourceHints,
                NewResult = parsedResult.Value!,
                CategoryOverrides = overrides,
                NumericTolerance = request.NumericTolerance
            };
            var result = await _comparison.CompareAsync(hostRequest, ct);
            if (result.IsFailure)
            {
                var error = result.Error!;
                return OldShare.Result<OdmNxShadowComparisonReportView>.Fail(
                    error.Message,
                    error.Code,
                    error.Details);
            }

            var report = result.Value!;
            return OldShare.Result<OdmNxShadowComparisonReportView>.Ok(new OdmNxShadowComparisonReportView(
                report.ScenarioId,
                report.NewRunId,
                report.TestItemId,
                report.ExternalReference,
                report.ComparedParameterCount,
                report.MatchedParameterCount,
                report.DifferenceCount,
                report.HasBlockingDifferences,
                report.Differences.Select(item => new OdmNxShadowDifferenceView(
                    item.Classification.ToString(),
                    item.Scope,
                    item.Key,
                    item.LegacyValue,
                    item.NewValue,
                    item.Message)).ToArray(),
                report.ComparedAtUtc));
        }
    }
}

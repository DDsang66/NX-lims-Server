using System.Text.Json;
using Microsoft.Extensions.Logging;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.Standard.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using OdmNx.Host.Application.Exchange;
using HostErrorCodes = OdmNx.Host.Application.Contracts.HostErrorCodes;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxAdapter
{
    /// <summary>
    /// 旧宿主求值适配器：把 CheckListItem / ConditionPool 映射为 P8-07 外部交换请求，
    /// 经传输边界调用 Host，再把结果映射回旧 ParamSet；旧业务不感知 Host 类型。
    /// </summary>
    internal sealed class OdmNxEvaluationAdapter : IOdmNxEvaluationPort
    {
        private readonly IOdmNxEvaluationTransport _transport;
        private readonly ILogger<OdmNxEvaluationAdapter> _logger;

        public OdmNxEvaluationAdapter(
            IOdmNxEvaluationTransport transport,
            ILogger<OdmNxEvaluationAdapter> logger)
        {
            _transport = transport ?? throw new ArgumentNullException(nameof(transport));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<Result<ParamSet>> EvaluateAsync(
            CheckListItem checkListItem,
            ConditionPool conditionPool,
            ParamSet? initialParamSet = null,
            CancellationToken cancellationToken = default)
        {
            if (checkListItem == null)
                return Result<ParamSet>.Fail("CheckListItem is required.", HostErrorCodes.InvalidRequest);
            if (conditionPool == null)
                return Result<ParamSet>.Fail("ConditionPool is required.", HostErrorCodes.InvalidRequest);

            var testItemId = checkListItem.TestItemId?.Value;
            if (string.IsNullOrWhiteSpace(testItemId))
                return Result<ParamSet>.Fail("CheckListItem TestItemId is required.", HostErrorCodes.InvalidRequest);

            var standardIds = (checkListItem.StandardIds ?? Enumerable.Empty<StandardId?>())
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Value))
                .Select(item => item!.Value)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var inputs = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in conditionPool.Conditions)
                inputs[pair.Key] = pair.Value;

            var buyerId = ReadString(inputs, "BuyerCode") ?? ReadString(inputs, "BuyerId");
            var packageId = ReadString(inputs, "SelectedPackageId")
                            ?? ReadString(inputs, "PackageId")
                            ?? ReadNestedString(inputs, "Manual", "SelectedPackage", "PackageId");
            var packageLineId = ReadString(inputs, "SelectedPackageLineId")
                                ?? ReadString(inputs, "PackageLineId")
                                ?? ReadNestedString(inputs, "Manual", "SelectedPackage", "LineId")
                                ?? ReadNestedString(inputs, "Manual", "SelectedPackage", "PackageLineId");
            var traceLevelRaw = ReadString(inputs, "TraceLevel");
            var traceLevel = string.Equals(traceLevelRaw?.Trim(), "None", StringComparison.OrdinalIgnoreCase)
                ? "None"
                : "Rules";
            var packageSelections = string.IsNullOrWhiteSpace(packageId)
                ? Array.Empty<EvaluationExchangePackageSelectionInputV1>()
                : new[] { new EvaluationExchangePackageSelectionInputV1(packageId, packageLineId) };

            var request = new EvaluationExchangeRequestV1
            {
                ContractVersion = HostEvaluationExchangeContract.CurrentVersion,
                TestItemId = testItemId,
                StandardIds = standardIds,
                BuyerId = string.IsNullOrWhiteSpace(buyerId) ? null : buyerId,
                PackageSelections = packageSelections,
                Inputs = inputs,
                TraceLevel = traceLevel,
                ExternalReference = checkListItem.CheckListId?.Value.ToString()
            };

            var transportResult = await _transport.EvaluateAsync(request, cancellationToken);
            if (transportResult.IsFailure)
            {
                var error = transportResult.Error!;
                _logger.LogWarning(
                    "ODM-NX Host evaluation failed. TestItemId={TestItemId}, ErrorCode={ErrorCode}, Message={Message}",
                    testItemId,
                    error.Code,
                    error.Message);
                return Result<ParamSet>.Fail(error.Message, error.Code, error.Details);
            }

            var data = transportResult.Value!;
            if (data.Validation.RequiresManualReview)
            {
                _logger.LogWarning(
                    "ODM-NX Host evaluation requires manual review. TestItemId={TestItemId}, RunId={RunId}, Conflicts={ConflictCount}",
                    testItemId,
                    data.RunId,
                    data.Validation.SourceConflicts.Count);
            }

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            if (initialParamSet != null)
            {
                foreach (var pair in initialParamSet.Values)
                    values[pair.Key] = pair.Value;
            }

            foreach (var pair in data.Parameters)
                values[pair.Key] = pair.Value;

            return Result<ParamSet>.Ok(ParamSet.Reconstruct(values));
        }

        private static string? ReadNestedString(
            IReadOnlyDictionary<string, object?> values,
            params string[] path)
        {
            object? current = values;
            foreach (var segment in path)
            {
                if (current is IReadOnlyDictionary<string, object?> readOnly &&
                    readOnly.TryGetValue(segment, out var next))
                {
                    current = next;
                    continue;
                }

                if (current is IDictionary<string, object?> dictionary &&
                    dictionary.TryGetValue(segment, out next))
                {
                    current = next;
                    continue;
                }

                if (current is JsonElement element &&
                    element.ValueKind == JsonValueKind.Object &&
                    element.TryGetProperty(segment, out var property))
                {
                    current = property;
                    continue;
                }

                return null;
            }

            return current switch
            {
                null => null,
                string text => text,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                JsonElement { ValueKind: JsonValueKind.Number } element => element.GetRawText(),
                _ => null
            };
        }

        private static string? ReadString(IReadOnlyDictionary<string, object?> values, string key)
        {
            if (!values.TryGetValue(key, out var value) || value == null)
                return null;

            return value switch
            {
                string text => text,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                _ => null
            };
        }
    }
}

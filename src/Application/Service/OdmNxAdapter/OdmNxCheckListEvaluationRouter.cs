using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxAdapter
{
    /// <summary>ODM-NX 旧业务求值路由模式。</summary>
    public enum OdmNxEvaluationMode
    {
        /// <summary>仅旧 ParamEngine（默认，不改变既有线上行为）。</summary>
        Legacy = 0,

        /// <summary>仅调用 ODM-NX Host 求值端口。</summary>
        Host = 1,

        /// <summary>旧引擎与 Host 双跑，记录差异日志，业务结果仍返回旧引擎。</summary>
        Shadow = 2
    }

    /// <summary>
    /// 旧业务 CheckListItem 求值路由实现：
    /// Legacy → 旧 ParamGenerationUseCaseService；
    /// Host → IOdmNxEvaluationPort；
    /// Shadow → 两者都执行并记录参数差异摘要，返回值保持旧链路。
    /// </summary>
    internal sealed class OdmNxCheckListEvaluationRouter : IOdmNxCheckListEvaluationRouter
    {
        private readonly IParamGenerationUseCaseService _legacy;
        private readonly IOdmNxEvaluationPort _host;
        private readonly ILogger<OdmNxCheckListEvaluationRouter> _logger;
        private readonly OdmNxEvaluationMode _mode;

        public OdmNxCheckListEvaluationRouter(
            IParamGenerationUseCaseService legacy,
            IOdmNxEvaluationPort host,
            IConfiguration configuration,
            ILogger<OdmNxCheckListEvaluationRouter> logger)
        {
            _legacy = legacy ?? throw new ArgumentNullException(nameof(legacy));
            _host = host ?? throw new ArgumentNullException(nameof(host));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
            _mode = ParseMode(configuration?["OdmNx:Evaluation:Mode"]);
        }

        public string Mode => _mode.ToString();

        public async Task<Result<ParamSet>> GenerateForCheckListItemAsync(
            CheckListItem checkListItem,
            ConditionPool pool,
            CancellationToken ct)
        {
            switch (_mode)
            {
                case OdmNxEvaluationMode.Host:
                    return await _host.EvaluateAsync(checkListItem, pool, null, ct);

                case OdmNxEvaluationMode.Shadow:
                    return await ShadowEvaluateAsync(checkListItem, pool, ct);

                default:
                    return await _legacy.GenerateForCheckListItemAsync(checkListItem, pool, ct);
            }
        }

        private async Task<Result<ParamSet>> ShadowEvaluateAsync(
            CheckListItem checkListItem,
            ConditionPool pool,
            CancellationToken ct)
        {
            Result<ParamSet> legacyResult;
            try
            {
                legacyResult = await _legacy.GenerateForCheckListItemAsync(checkListItem, pool, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "ODM-NX shadow evaluation: legacy path threw. TestItemId={TestItemId}, CheckListId={CheckListId}",
                    checkListItem.TestItemId?.Value,
                    checkListItem.CheckListId?.Value);
                legacyResult = Result<ParamSet>.Fail(ex.Message, "ODM_NX_SHADOW_LEGACY_EXCEPTION");
            }

            Result<ParamSet>? hostResult = null;
            try
            {
                hostResult = await _host.EvaluateAsync(checkListItem, pool, null, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "ODM-NX shadow evaluation: host path threw. TestItemId={TestItemId}, CheckListId={CheckListId}",
                    checkListItem.TestItemId?.Value,
                    checkListItem.CheckListId?.Value);
            }

            LogShadowSummary(checkListItem, legacyResult, hostResult);
            return legacyResult;
        }

        private void LogShadowSummary(
            CheckListItem checkListItem,
            Result<ParamSet> legacyResult,
            Result<ParamSet>? hostResult)
        {
            var testItemId = checkListItem.TestItemId?.Value;
            var checkListId = checkListItem.CheckListId?.Value;
            if (hostResult is null)
            {
                _logger.LogWarning(
                    "ODM-NX shadow evaluation: host result unavailable. TestItemId={TestItemId}, CheckListId={CheckListId}",
                    testItemId,
                    checkListId);
                return;
            }

            if (legacyResult.IsFailure || hostResult.Value!.IsSuccess is false)
            {
                _logger.LogWarning(
                    "ODM-NX shadow evaluation: result failure. TestItemId={TestItemId}, CheckListId={CheckListId}, LegacySuccess={LegacySuccess}, LegacyError={LegacyError}, HostSuccess={HostSuccess}, HostError={HostError}",
                    testItemId,
                    checkListId,
                    legacyResult.IsSuccess,
                    legacyResult.IsSuccess ? null : legacyResult.Error,
                    hostResult.Value!.IsSuccess,
                    hostResult.Value!.IsSuccess ? null : hostResult.Value!.Error);
                return;
            }

            var legacyValues = legacyResult.Value?.Values ??
                               new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var hostValues = hostResult.Value!.Value?.Values ??
                             new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            var keys = legacyValues.Keys
                .Union(hostValues.Keys, StringComparer.OrdinalIgnoreCase)
                .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var differences = new List<string>();
            foreach (var key in keys)
            {
                var hasLegacy = legacyValues.TryGetValue(key, out var legacyValue);
                var hasHost = hostValues.TryGetValue(key, out var hostValue);
                if (hasLegacy == hasHost &&
                    string.Equals(
                        JsonSerializer.Serialize(legacyValue),
                        JsonSerializer.Serialize(hostValue),
                        StringComparison.Ordinal))
                {
                    continue;
                }

                differences.Add($"{key}: legacy={(hasLegacy ? JsonSerializer.Serialize(legacyValue) : "<missing>")}, host={(hasHost ? JsonSerializer.Serialize(hostValue) : "<missing>")}");
            }

            if (differences.Count == 0)
            {
                _logger.LogInformation(
                    "ODM-NX shadow evaluation: values match. TestItemId={TestItemId}, CheckListId={CheckListId}, ParameterCount={ParameterCount}",
                    testItemId,
                    checkListId,
                    keys.Length);
                return;
            }

            _logger.LogWarning(
                "ODM-NX shadow evaluation: value differences detected. TestItemId={TestItemId}, CheckListId={CheckListId}, DifferenceCount={DifferenceCount}, Preview={Preview}",
                testItemId,
                checkListId,
                differences.Count,
                string.Join(" | ", differences.Take(10)));
        }

        private static OdmNxEvaluationMode ParseMode(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return OdmNxEvaluationMode.Legacy;
            return Enum.TryParse<OdmNxEvaluationMode>(raw.Trim(), true, out var mode) && Enum.IsDefined(mode)
                ? mode
                : OdmNxEvaluationMode.Legacy;
        }
    }
}

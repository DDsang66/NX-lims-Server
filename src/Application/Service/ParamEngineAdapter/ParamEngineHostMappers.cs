using System.Text.Json;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using OdmNx.ParamEngine.Core.Evaluation;

namespace NX_lims_Softlines_Command_System.src.Application.Service.ParamEngineAdapter
{
    /// <summary>
    /// NX-lims 宿主聚合与 ODM-NX 核心交换模型之间的纯映射工具。
    /// 只做结构与值搬运，不访问数据库、不执行业务规则，也不把宿主实体泄露进核心。
    /// </summary>
    public static class ParamEngineHostMappers
    {
        /// <summary>
        /// 把宿主 <see cref="ConditionPool"/> 的条件复制为大小写不敏感的新字典，
        /// 供 <see cref="ParamEvaluationRequest.Conditions"/> 使用；不修改原条件池。
        /// </summary>
        public static Dictionary<string, object?> ToConditions(ConditionPool pool)
        {
            ArgumentNullException.ThrowIfNull(pool);

            var conditions = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in pool.Conditions)
                conditions[pair.Key] = pair.Value;

            return conditions;
        }

        /// <summary>
        /// 从 CheckListItem、当前条件池与本层计划组装核心请求。
        /// testItemId/standardIds/buyerCode/isIndividualTraveler 仅作为宿主审计元数据透传；
        /// 实际规则集由本层 <see cref="ParamEngineLayerPlan.RuleSetVersion"/> 决定。
        /// </summary>
        public static ParamEvaluationRequest CreateRequest(
            CheckListItem checkListItem,
            ConditionPool pool,
            ParamEngineLayerPlan plan)
        {
            ArgumentNullException.ThrowIfNull(checkListItem);
            ArgumentNullException.ThrowIfNull(pool);
            ArgumentNullException.ThrowIfNull(plan);

            var standardIds = new List<string>();
            if (checkListItem.StandardIds != null)
            {
                foreach (var standardId in checkListItem.StandardIds)
                {
                    if (standardId != null && !string.IsNullOrWhiteSpace(standardId.Value))
                        standardIds.Add(standardId.Value);
                }
            }

            return new ParamEvaluationRequest
            {
                TestItemId = checkListItem.TestItemId?.Value ?? string.Empty,
                StandardIds = standardIds,
                Conditions = ToConditions(pool),
                BuyerCode = ReadStringCondition(pool, "BuyerCode"),
                IsIndividualTraveler = ReadBoolCondition(pool, "BuyerIsIndividualTraveler"),
                RuleSetVersion = plan.RuleSetVersion,
                TraceLevel = plan.TraceLevel
            };
        }

        /// <summary>
        /// 把核心返回的参数结果转换为宿主 <see cref="ParamSet"/>。
        /// </summary>
        public static ParamSet ToParamSet(IReadOnlyDictionary<string, object?> parameters)
        {
            ArgumentNullException.ThrowIfNull(parameters);

            var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in parameters)
                values[pair.Key] = pair.Value;

            return ParamSet.Reconstruct(values);
        }

        /// <summary>
        /// 把核心返回的参数按宿主 ParamSet 的覆盖语义合并进目标参数集。
        /// </summary>
        public static void MergeIntoParamSet(
            ParamSet target,
            IReadOnlyDictionary<string, object?> parameters)
        {
            ArgumentNullException.ThrowIfNull(target);
            ArgumentNullException.ThrowIfNull(parameters);

            target.Merge(ToParamSet(parameters));
        }

        /// <summary>
        /// 把核心返回的参数合并回条件池，供后续分层调用作为条件读取（宿主多轮回流）。
        /// </summary>
        public static void MergeParametersIntoConditions(
            ConditionPool pool,
            IReadOnlyDictionary<string, object?> parameters)
        {
            ArgumentNullException.ThrowIfNull(pool);
            ArgumentNullException.ThrowIfNull(parameters);

            var merged = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var pair in parameters)
                merged[pair.Key] = pair.Value;

            pool.Merge(merged);
        }

        /// <summary>
        /// 尝试从条件池读取字符串类型的宿主元数据（BuyerCode），兼容字符串与 JSON 字符串值。
        /// </summary>
        private static string? ReadStringCondition(ConditionPool pool, string key)
        {
            if (!pool.Conditions.TryGetValue(key, out var value) || value == null)
                return null;

            return value switch
            {
                string text => text,
                JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
                _ => null
            };
        }

        /// <summary>
        /// 尝试从条件池读取布尔类型的宿主元数据（BuyerIsIndividualTraveler），兼容布尔与布尔字符串。
        /// </summary>
        private static bool ReadBoolCondition(ConditionPool pool, string key)
        {
            if (!pool.Conditions.TryGetValue(key, out var value) || value == null)
                return false;

            return value switch
            {
                bool boolean => boolean,
                string text when bool.TryParse(text, out var parsed) => parsed,
                JsonElement { ValueKind: JsonValueKind.True } => true,
                JsonElement { ValueKind: JsonValueKind.False } => false,
                JsonElement { ValueKind: JsonValueKind.String } element
                    when bool.TryParse(element.GetString(), out var parsed) => parsed,
                _ => false
            };
        }
    }
}

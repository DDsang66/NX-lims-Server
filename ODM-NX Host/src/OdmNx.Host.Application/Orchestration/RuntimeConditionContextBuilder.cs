using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>
/// 中性运行期条件上下文构造器：合并请求输入、前序层生成输出与结构化套餐选择上下文
/// （<c>Manual.SelectedPackage</c> / <c>Manual.Selections</c> 及兼容字段 <c>MenuName</c>）。
/// </summary>
internal static class RuntimeConditionContextBuilder
{
    /// <summary>
    /// 构造条件字典：前序生成值作为基础，请求输入覆盖生成值，最后附加结构化 Manual 上下文。
    /// </summary>
    public static Dictionary<string, object?> Build(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        IReadOnlyDictionary<string, object?>? generated = null,
        IReadOnlySet<string>? sealedParameters = null,
        IReadOnlySet<string>? hiddenParameters = null)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        if (generated is not null)
        {
            foreach (var pair in generated)
            {
                if (IsInternalControlKey(pair.Key) ||
                    (hiddenParameters is not null && hiddenParameters.Contains(pair.Key)))
                {
                    continue;
                }

                values[pair.Key] = pair.Value;
            }
        }

        foreach (var pair in request.Inputs)
        {
            if (IsInternalControlKey(pair.Key) ||
                (hiddenParameters is not null && hiddenParameters.Contains(pair.Key)))
            {
                continue;
            }

            if (sealedParameters is not null &&
                sealedParameters.Contains(pair.Key) &&
                values.ContainsKey(pair.Key))
            {
                continue;
            }

            values[pair.Key] = pair.Value;
        }

        if (!values.ContainsKey("BuyerCode") && !string.IsNullOrWhiteSpace(request.BuyerId))
            values["BuyerCode"] = request.BuyerId;

        AppendManualContext(values, request, packageSelections);
        return values;
    }

    private static bool IsInternalControlKey(string key)
        => key.StartsWith(HostCapabilityControlOutputs.ProviderPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>附加套餐选择结构到条件字典。</summary>
    private static void AppendManualContext(
        Dictionary<string, object?> values,
        EvaluationRequest request,
        PackageSelectionResolution packageSelections)
    {
        var decisions = packageSelections.Decisions;
        if (decisions.Count == 0)
            return;

        var selectionEntries = decisions
            .Select(decision => new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["PackageId"] = decision.PackageId,
                ["PackageLineId"] = decision.PackageLineId,
                ["MenuName"] = decision.MenuName,
                ["TestItemId"] = decision.TestItemId ?? request.TestItemId
            })
            .ToList<object?>();

        var selected = decisions.FirstOrDefault(decision =>
                string.Equals(decision.TestItemId, request.TestItemId, StringComparison.OrdinalIgnoreCase))
            ?? decisions[0];

        var selectedPackage = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["PackageId"] = selected.PackageId,
            ["PackageLineId"] = selected.PackageLineId,
            ["MenuName"] = selected.MenuName,
            ["TestItemId"] = selected.TestItemId ?? request.TestItemId
        };

        values["Manual"] = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["SelectedPackage"] = selectedPackage,
            ["Selections"] = selectionEntries
        };

        if (!values.ContainsKey("MenuName") && selected.MenuName is not null)
            values["MenuName"] = selected.MenuName;
    }
}

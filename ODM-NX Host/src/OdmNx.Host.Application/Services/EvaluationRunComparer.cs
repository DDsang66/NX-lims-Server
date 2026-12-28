using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Services;

/// <summary>确定性回放结果对比器：比较 Outcome / Parameters / Validation / 来源与层执行摘要。</summary>
internal static class EvaluationRunComparer
{
    /// <summary>比较原始结果与回放结果；TraceTruncated 时跳过 RuleTraces 对比。</summary>
    public static IReadOnlyList<EvaluationReplayDifference> Compare(
        EvaluationRunResult stored,
        EvaluationRunResult replayed,
        bool traceTruncated)
    {
        var differences = new List<EvaluationReplayDifference>();

        CompareValue(
            differences,
            "Outcome",
            "Outcome",
            stored.Outcome,
            replayed.Outcome);

        CompareParameters(differences, stored, replayed);
        CompareValidation(differences, stored.Validation, replayed.Validation);
        CompareSelectedResolutions(differences, stored, replayed);
        CompareLayerExecutions(differences, stored, replayed, traceTruncated);

        return differences;
    }

    private static void CompareParameters(
        List<EvaluationReplayDifference> differences,
        EvaluationRunResult stored,
        EvaluationRunResult replayed)
    {
        var keys = stored.Parameters.Keys
            .Union(replayed.Parameters.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var key in keys)
        {
            var hasStored = stored.Parameters.TryGetValue(key, out var storedValue);
            var hasReplayed = replayed.Parameters.TryGetValue(key, out var replayedValue);
            if (!hasStored || !hasReplayed ||
                !string.Equals(
                    EvaluationRunJson.SerializeValue(storedValue),
                    EvaluationRunJson.SerializeValue(replayedValue),
                    StringComparison.Ordinal))
            {
                differences.Add(new EvaluationReplayDifference(
                    "Parameters",
                    $"Parameters.{key}",
                    hasStored ? EvaluationRunJson.SerializeValue(storedValue) : null,
                    hasReplayed ? EvaluationRunJson.SerializeValue(replayedValue) : null,
                    !hasStored ? "Missing in stored result." : !hasReplayed ? "Missing in replayed result." : "Value differs."));
            }
        }
    }

    private static void CompareValidation(
        List<EvaluationReplayDifference> differences,
        EvaluationValidationResult stored,
        EvaluationValidationResult replayed)
    {
        CompareValue(differences, "Validation", "Validation.Status", stored.Status, replayed.Status);
        CompareValue(
            differences,
            "Validation",
            "Validation.RequiresManualReview",
            stored.RequiresManualReview,
            replayed.RequiresManualReview);

        CompareSortedList(
            differences,
            "Validation",
            "Validation.Items",
            stored.Items,
            replayed.Items,
            item => $"{item.GroupKey}|{item.ParamName}");

        CompareSortedList(
            differences,
            "Validation",
            "Validation.ParameterValidations",
            stored.ParameterValidations,
            replayed.ParameterValidations,
            item => item.ParamName);

        CompareSortedList(
            differences,
            "Validation",
            "Validation.SourceConflicts",
            stored.SourceConflicts,
            replayed.SourceConflicts,
            item => $"{item.ParamName}|{item.ReasonCode}");
    }

    private static void CompareSelectedResolutions(
        List<EvaluationReplayDifference> differences,
        EvaluationRunResult stored,
        EvaluationRunResult replayed)
    {
        var storedSelected = selectedMap(stored);
        var replayedSelected = selectedMap(replayed);
        var keys = storedSelected.Keys
            .Union(replayedSelected.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase);

        foreach (var key in keys)
        {
            storedSelected.TryGetValue(key, out var storedResolution);
            replayedSelected.TryGetValue(key, out var replayedResolution);
            var storedText = storedResolution is null ? null : EvaluationRunJson.SerializeValue(storedResolution);
            var replayedText = replayedResolution is null ? null : EvaluationRunJson.SerializeValue(replayedResolution);
            if (!string.Equals(storedText, replayedText, StringComparison.Ordinal))
            {
                differences.Add(new EvaluationReplayDifference(
                    "ParameterResolutions",
                    $"ParameterResolutions.{key}",
                    storedText,
                    replayedText,
                    "Selected resolution differs."));
            }
        }

        static Dictionary<string, ParameterResolution> selectedMap(EvaluationRunResult result)
        {
            var map = new Dictionary<string, ParameterResolution>(StringComparer.OrdinalIgnoreCase);
            foreach (var resolution in result.ParameterResolutions.Where(item => item.IsSelected))
                map[resolution.ParamName] = resolution;
            return map;
        }
    }

    private static void CompareLayerExecutions(
        List<EvaluationReplayDifference> differences,
        EvaluationRunResult stored,
        EvaluationRunResult replayed,
        bool traceTruncated)
    {
        var storedByKey = stored.LayerExecutions.ToDictionary(item => item.LayerKey, StringComparer.OrdinalIgnoreCase);
        var replayedByKey = replayed.LayerExecutions.ToDictionary(item => item.LayerKey, StringComparer.OrdinalIgnoreCase);
        var keys = storedByKey.Keys
            .Union(replayedByKey.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase);

        foreach (var key in keys)
        {
            storedByKey.TryGetValue(key, out var storedLayer);
            replayedByKey.TryGetValue(key, out var replayedLayer);
            if (storedLayer is null || replayedLayer is null)
            {
                differences.Add(new EvaluationReplayDifference(
                    "LayerExecutions",
                    $"LayerExecutions.{key}",
                    storedLayer is null ? null : key,
                    replayedLayer is null ? null : key,
                    "Layer execution presence differs."));
                continue;
            }

            var storedSummary = new
            {
                storedLayer.ScopeType,
                storedLayer.ScopeKey,
                storedLayer.RuleSetReference,
                AssignedParameters = storedLayer.AssignedParameters.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray()
            };
            var replayedSummary = new
            {
                replayedLayer.ScopeType,
                replayedLayer.ScopeKey,
                replayedLayer.RuleSetReference,
                AssignedParameters = replayedLayer.AssignedParameters.OrderBy(item => item, StringComparer.OrdinalIgnoreCase).ToArray()
            };
            CompareValue(
                differences,
                "LayerExecutions",
                $"LayerExecutions.{key}",
                storedSummary,
                replayedSummary);

            if (!traceTruncated)
            {
                CompareValue(
                    differences,
                    "LayerExecutions",
                    $"LayerExecutions.{key}.RuleTraces",
                    storedLayer.RuleTraces,
                    replayedLayer.RuleTraces);
            }
        }
    }

    private static void CompareSortedList<T>(
        List<EvaluationReplayDifference> differences,
        string category,
        string path,
        IReadOnlyList<T> stored,
        IReadOnlyList<T> replayed,
        Func<T, string> sortKeySelector)
    {
        var storedList = stored.OrderBy(sortKeySelector, StringComparer.OrdinalIgnoreCase).ToList();
        var replayedList = replayed.OrderBy(sortKeySelector, StringComparer.OrdinalIgnoreCase).ToList();
        CompareValue(differences, category, path, storedList, replayedList);
    }

    private static void CompareValue(
        List<EvaluationReplayDifference> differences,
        string category,
        string path,
        object? stored,
        object? replayed)
    {
        var storedText = EvaluationRunJson.SerializeValue(stored);
        var replayedText = EvaluationRunJson.SerializeValue(replayed);
        if (string.Equals(storedText, replayedText, StringComparison.Ordinal))
            return;

        differences.Add(new EvaluationReplayDifference(
            category,
            path,
            storedText,
            replayedText,
            "Value differs."));
    }
}

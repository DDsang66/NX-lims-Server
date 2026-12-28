using System.Globalization;
using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// P8-11 中性影子对比器：不依赖旧 NX-lims 类型，只比较中性旧参数快照与新 Exchange 结果。
/// 输出参数差异与来源差异，并支持按参数名人工分类覆盖。
/// </summary>
public sealed class ShadowComparisonService : IShadowComparisonService
{
    private readonly IClock _clock;

    /// <summary>注入时钟（用于报告 ComparedAtUtc）。</summary>
    public ShadowComparisonService(IClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public Task<Result<ShadowComparisonReport>> CompareAsync(
        ShadowComparisonRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Task.FromResult(Result<ShadowComparisonReport>.Fail(
                HostErrorCodes.InvalidRequest,
                "Shadow comparison request is required."));
        if (request.NewResult is null)
            return Task.FromResult(Result<ShadowComparisonReport>.Fail(
                HostErrorCodes.InvalidRequest,
                "Shadow comparison new result is required."));
        if (request.NumericTolerance < 0)
            return Task.FromResult(Result<ShadowComparisonReport>.Fail(
                HostErrorCodes.InvalidRequest,
                "Numeric tolerance must be >= 0."));

        var legacy = request.LegacyParameters ??
                     new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var newParameters = request.NewResult.Parameters ??
                            new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        var differences = new List<ShadowComparisonDifference>();
        var keys = legacy.Keys
            .Union(newParameters.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var matched = 0;

        foreach (var key in keys)
        {
            var hasLegacy = legacy.TryGetValue(key, out var legacyValue);
            var hasNew = newParameters.TryGetValue(key, out var newValue);
            if (hasLegacy && hasNew && ValuesEquivalent(legacyValue, newValue, request.NumericTolerance))
            {
                matched++;
                continue;
            }

            var legacyText = hasLegacy ? EvaluationRunJson.SerializeValue(legacyValue) : null;
            var newText = hasNew ? EvaluationRunJson.SerializeValue(newValue) : null;
            var classification = ResolveClassification(
                request,
                key,
                hasLegacy,
                hasNew,
                newValue,
                legacyValue);
            var message = !hasLegacy
                ? "Parameter exists only in new Host result."
                : !hasNew
                    ? "Parameter exists only in legacy snapshot."
                    : "Parameter value differs.";
            differences.Add(new ShadowComparisonDifference(
                classification,
                "Parameters",
                key,
                legacyText,
                newText,
                message));
        }

        CompareSources(request, differences);

        var ordered = differences
            .OrderBy(item => item.Scope, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Key, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Message, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var hasBlocking = ordered.Any(item =>
            item.Classification is ShadowDifferenceCategory.LegacyBug
                or ShadowDifferenceCategory.NewBug
                or ShadowDifferenceCategory.SemanticsToConfirm);

        return Task.FromResult(Result<ShadowComparisonReport>.Ok(new ShadowComparisonReport
        {
            ScenarioId = request.ScenarioId?.Trim() ?? string.Empty,
            NewRunId = request.NewResult.RunId,
            TestItemId = request.NewResult.TestItemId,
            ExternalReference = request.NewResult.ExternalReference,
            ComparedParameterCount = keys.Length,
            MatchedParameterCount = matched,
            DifferenceCount = ordered.Length,
            HasBlockingDifferences = hasBlocking,
            Differences = ordered,
            ComparedAtUtc = DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc)
        }));
    }

    private static void CompareSources(
        ShadowComparisonRequest request,
        List<ShadowComparisonDifference> differences)
    {
        if (request.LegacySourceHints is null || request.LegacySourceHints.Count == 0)
            return;

        var newSources = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        foreach (var resolution in request.NewResult.ParameterResolutions ?? Array.Empty<Exchange.EvaluationExchangeParameterResolutionV1>())
        {
            if (!resolution.IsSelected)
                continue;
            newSources[resolution.ParamName] =
                !string.IsNullOrWhiteSpace(resolution.RuleSetReference)
                    ? resolution.RuleSetReference
                    : resolution.SourceLayerKey;
        }

        var keys = request.LegacySourceHints.Keys
            .Union(newSources.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(key => key, StringComparer.OrdinalIgnoreCase);
        foreach (var key in keys)
        {
            var hasLegacy = request.LegacySourceHints.TryGetValue(key, out var legacySource);
            var hasNew = newSources.TryGetValue(key, out var newSource);
            if (hasLegacy == hasNew &&
                string.Equals(legacySource?.Trim(), newSource?.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var classification = ResolveOverride(request, key)
                                 ?? ShadowDifferenceCategory.SemanticsToConfirm;
            differences.Add(new ShadowComparisonDifference(
                classification,
                "ParameterSources",
                key,
                hasLegacy ? legacySource : null,
                hasNew ? newSource : null,
                !hasLegacy
                    ? "Selected source exists only in new Host result."
                    : !hasNew
                        ? "Legacy source hint has no selected new Host source."
                        : "Selected source differs."));
        }
    }

    private static ShadowDifferenceCategory ResolveClassification(
        ShadowComparisonRequest request,
        string key,
        bool hasLegacy,
        bool hasNew,
        object? newValue,
        object? legacyValue)
    {
        var overridden = ResolveOverride(request, key);
        if (overridden.HasValue)
            return overridden.Value;

        if (hasNew && IsNotApplicable(newValue) && (!hasLegacy || !IsNotApplicable(legacyValue)))
            return ShadowDifferenceCategory.ExpectedDesignDifference;

        return ShadowDifferenceCategory.SemanticsToConfirm;
    }

    private static ShadowDifferenceCategory? ResolveOverride(ShadowComparisonRequest request, string key)
    {
        if (request.CategoryOverrides is null)
            return null;
        if (request.CategoryOverrides.TryGetValue(key, out var category))
            return category;
        foreach (var pair in request.CategoryOverrides)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
                return pair.Value;
        }

        return null;
    }

    private static bool IsNotApplicable(object? value)
        => value is string text && string.Equals(text.Trim(), "N/A", StringComparison.OrdinalIgnoreCase);

    private static bool ValuesEquivalent(object? legacyValue, object? newValue, decimal tolerance)
    {
        if (legacyValue is null || newValue is null)
            return legacyValue is null && newValue is null;

        legacyValue = Normalize(legacyValue);
        newValue = Normalize(newValue);
        if (TryDecimal(legacyValue, out var legacyNumber) && TryDecimal(newValue, out var newNumber))
            return Math.Abs(legacyNumber - newNumber) <= tolerance;

        if (legacyValue is string legacyString && newValue is string newString)
            return string.Equals(legacyString, newString, StringComparison.Ordinal);

        if (legacyValue is bool legacyBool && newValue is bool newBool)
            return legacyBool == newBool;

        if (legacyValue is System.Collections.IDictionary legacyDict &&
            newValue is System.Collections.IDictionary newDict)
        {
            if (legacyDict.Count != newDict.Count)
                return false;
            foreach (System.Collections.DictionaryEntry entry in legacyDict)
            {
                if (entry.Key is not string key || !newDict.Contains(key))
                    return false;
                if (!ValuesEquivalent(entry.Value, newDict[key], tolerance))
                    return false;
            }

            return true;
        }

        if (legacyValue is System.Collections.IEnumerable legacyList &&
            legacyValue is not string &&
            newValue is System.Collections.IEnumerable newList &&
            newValue is not string)
        {
            var left = legacyList.Cast<object?>().ToArray();
            var right = newList.Cast<object?>().ToArray();
            if (left.Length != right.Length)
                return false;
            for (var i = 0; i < left.Length; i++)
            {
                if (!ValuesEquivalent(left[i], right[i], tolerance))
                    return false;
            }

            return true;
        }

        return string.Equals(
            EvaluationRunJson.SerializeValue(legacyValue),
            EvaluationRunJson.SerializeValue(newValue),
            StringComparison.Ordinal);
    }

    private static object? Normalize(object? value)
    {
        if (value is not JsonElement element)
            return value;
        return EvaluationRunJson.SerializeValue(value) is var json
            ? JsonSerializer.Deserialize<object?>(json, EvaluationRunJson.Options)
            : value;
    }

    private static bool TryDecimal(object? value, out decimal number)
    {
        switch (value)
        {
            case byte v:
                number = v;
                return true;
            case sbyte v:
                number = v;
                return true;
            case short v:
                number = v;
                return true;
            case ushort v:
                number = v;
                return true;
            case int v:
                number = v;
                return true;
            case uint v:
                number = v;
                return true;
            case long v:
                number = v;
                return true;
            case ulong v:
                number = v;
                return true;
            case float v when !float.IsNaN(v) && !float.IsInfinity(v):
                number = (decimal)v;
                return true;
            case double v when !double.IsNaN(v) && !double.IsInfinity(v):
                number = (decimal)v;
                return true;
            case decimal v:
                number = v;
                return true;
            case string text when decimal.TryParse(
                text,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var parsed):
                number = parsed;
                return true;
            default:
                number = 0;
                return false;
        }
    }
}

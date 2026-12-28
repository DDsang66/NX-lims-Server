namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration
{
    /// <summary>P8-11 中性影子对比请求：旧 ParamSet 快照 + 新 Host Exchange 成功响应 JSON。</summary>
    public sealed record OdmNxShadowComparisonRequest(
        string ScenarioId,
        IReadOnlyDictionary<string, object?> LegacyParameters,
        string NewResultJson,
        IReadOnlyDictionary<string, string?>? LegacySourceHints = null,
        IReadOnlyDictionary<string, string>? CategoryOverrides = null,
        decimal NumericTolerance = 0.0001m);

    public sealed record OdmNxShadowDifferenceView(
        string Classification,
        string Scope,
        string Key,
        string? LegacyValue,
        string? NewValue,
        string Message);

    public sealed record OdmNxShadowComparisonReportView(
        string ScenarioId,
        Guid? NewRunId,
        string TestItemId,
        string? ExternalReference,
        int ComparedParameterCount,
        int MatchedParameterCount,
        int DifferenceCount,
        bool HasBlockingDifferences,
        IReadOnlyList<OdmNxShadowDifferenceView> Differences,
        DateTime ComparedAtUtc);
}

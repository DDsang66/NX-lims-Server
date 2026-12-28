namespace OdmNx.Host.Application.Contracts;

/// <summary>
/// 模拟编排（plan-only）结果：只解析套餐/适用性/控制层/完整求值计划，
/// 不执行普通规则层、不生成运行记录、不写数据库。
/// </summary>
public sealed record EvaluationPlanPreview
{
    public EvaluationOutcome Outcome { get; init; }

    public IReadOnlyList<PackageSelectionDecision> PackageSelections { get; init; } =
        Array.Empty<PackageSelectionDecision>();

    public IReadOnlyList<ApplicabilityDecision> ApplicabilityDecisions { get; init; } =
        Array.Empty<ApplicabilityDecision>();

    /// <summary>完整求值计划（含控制层、普通层、有效需求与计划诊断）。</summary>
    public EvaluationPlanSnapshot Plan { get; init; } =
        new(Array.Empty<EvaluationPlanLayer>(), Array.Empty<EffectiveRequirement>(), Array.Empty<EvaluationDiagnostic>());

    /// <summary>控制层执行产出（供需求组激活条件；仅控制层执行，不执行普通层）。</summary>
    public IReadOnlyDictionary<string, object?> ControlOutputs { get; init; } =
        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<EvaluationDiagnostic> Diagnostics { get; init; } =
        Array.Empty<EvaluationDiagnostic>();

    public DateTime PreviewedAtUtc { get; init; }
}

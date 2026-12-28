using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>套餐选择解析器端口：根据买家配置与中性选择输入产出套餐行选择决策。</summary>
public interface IPackageSelectionResolver
{
    /// <summary>解析本次求值的套餐选择；未配置买家时返回空决策。</summary>
    Task<Result<PackageSelectionResolution>> ResolveAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>适用性解析器端口：结合适用性策略与授权覆盖指令产出 N/A/强制适用决策。</summary>
public interface IApplicabilityResolver
{
    /// <summary>解析本次求值的适用性决策与总体结论。</summary>
    Task<Result<ApplicabilityResolution>> ResolveAsync(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        CancellationToken cancellationToken = default);
}

/// <summary>求值计划解析器端口：控制策略分层、需求展开与依赖 DAG 拓扑排序。</summary>
public interface IEvaluationPlanResolver
{
    /// <summary>解析控制输出层（RequirementPolicy / BuyerManual RequirementPolicy）。</summary>
    Task<Result<ControlLayerResolution>> ResolveControlLayersAsync(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        ApplicabilityResolution applicability,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 基于控制输出展开有效需求并生成完整（已拓扑排序的）求值计划。
    /// <paramref name="controlLayers"/> 会包含在计划快照前部，供重放/审计。
    /// </summary>
    Task<Result<EvaluationPlanSnapshot>> ResolveAsync(
        EvaluationRequest request,
        PackageSelectionResolution packageSelections,
        ApplicabilityResolution applicability,
        IReadOnlyDictionary<string, object?> controlOutputs,
        IReadOnlyList<EvaluationPlanLayer> controlLayers,
        CancellationToken cancellationToken = default);
}

/// <summary>中性求值编排器端口：套餐选择 → 适用性 → 计划解析 → 分层调用 Core → 结果汇总。</summary>
public interface IEvaluationOrchestrator
{
    /// <summary>执行一次中性求值；输入/配置错误返回失败结果，正常执行返回运行结果（含 N/A 结论）。</summary>
    Task<Result<EvaluationRunResult>> EvaluateAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 模拟编排（plan-only）：解析套餐/适用性/控制层与完整求值计划，不执行普通规则层、不落库。
    /// 控制层仍会执行以得到需求组激活所需的控制输出。
    /// </summary>
    Task<Result<EvaluationPlanPreview>> PreviewPlanAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 按已保存的 EvaluationPlanSnapshot 做确定性回放（不重新解析当前配置）；
    /// 规则集通过精确 Reference 读取，回放运行时允许 Archived 快照。
    /// </summary>
    Task<Result<EvaluationRunResult>> ReplayAsync(
        EvaluationRequest request,
        EvaluationRunResult storedResult,
        CancellationToken cancellationToken = default);
}

using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>P8-11 中性影子对比服务端口：旧 ParamSet 快照 vs 新 EvaluationRunResult（Exchange DTO）。</summary>
public interface IShadowComparisonService
{
    /// <summary>对比旧链路参数/来源快照与新 Host 结果，输出可分类差异报告。</summary>
    Task<Result<ShadowComparisonReport>> CompareAsync(
        ShadowComparisonRequest request,
        CancellationToken cancellationToken = default);
}

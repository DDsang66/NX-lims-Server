using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Ports;

namespace OdmNx.Host.Authoring.Preview;

/// <summary>Authoring 预览器：编译并通过 Core 运行时 Dry-run，不落库。</summary>
public interface IRuleAuthoringPreviewRunner
{
    /// <summary>执行一次内存预览，返回参数、Trace 与诊断。</summary>
    Task<RuleAuthoringPreviewResult> PreviewAsync(
        RuleAuthoringPreviewRequest request,
        CancellationToken cancellationToken = default);
}

/// <summary>Authoring 预览器实现。</summary>
public sealed class RuleAuthoringPreviewRunner : IRuleAuthoringPreviewRunner
{
    private readonly IRuleAuthoringCompiler _compiler;
    private readonly IConditionEvaluator _conditionEvaluator;

    /// <summary>注入编译器和 Core 条件求值器；默认使用 Core ConditionEvaluator。</summary>
    public RuleAuthoringPreviewRunner(
        IRuleAuthoringCompiler compiler,
        IConditionEvaluator? conditionEvaluator = null)
    {
        _compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
        _conditionEvaluator = conditionEvaluator ?? new ConditionEvaluator();
    }

    /// <inheritdoc />
    public async Task<RuleAuthoringPreviewResult> PreviewAsync(
        RuleAuthoringPreviewRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return new RuleAuthoringPreviewResult
            {
                Diagnostics = new[]
                {
                    new RuleAuthoringDiagnostic(
                        RuleAuthoringDiagnosticCodes.FormatUnsupported,
                        RuleAuthoringDiagnosticSeverity.Error,
                        "Preview request is required.",
                        RuleAuthoringFormat.CanonicalJson)
                }
            };
        }

        var compilation = _compiler.Compile(request.Source);
        if (!compilation.IsValid || compilation.Snapshot is null)
        {
            return new RuleAuthoringPreviewResult
            {
                Compilation = compilation,
                Diagnostics = compilation.Diagnostics
            };
        }

        var runtime = new ParamEngineRuntime(
            new FixedSnapshotProvider(compilation.Snapshot),
            _conditionEvaluator);
        var evaluation = await runtime.EvaluateAsync(
            new ParamEvaluationRequest
            {
                RuleSetVersion = compilation.Snapshot.Version,
                Conditions = request.Conditions ?? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase),
                TraceLevel = request.TraceLevel
            },
            cancellationToken);

        return new RuleAuthoringPreviewResult
        {
            Compilation = compilation,
            Parameters = evaluation.Parameters,
            RuleTraces = evaluation.RuleTraces,
            Diagnostics = compilation.Diagnostics
        };
    }

    private sealed class FixedSnapshotProvider : IParamRuleSetProvider
    {
        private readonly RuleSetSnapshot _snapshot;

        public FixedSnapshotProvider(RuleSetSnapshot snapshot)
        {
            _snapshot = snapshot;
        }

        public Task<RuleSetSnapshot?> GetAsync(string? version, CancellationToken cancellationToken = default)
            => Task.FromResult<RuleSetSnapshot?>(_snapshot);
    }
}

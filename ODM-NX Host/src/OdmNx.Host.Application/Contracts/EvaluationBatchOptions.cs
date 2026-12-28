namespace OdmNx.Host.Application.Contracts;

/// <summary>批量求值应用服务配置。</summary>
public sealed class EvaluationBatchOptions
{
    /// <summary>单次批量请求允许的最大条目数；默认 100。</summary>
    public int MaxItems { get; set; } = 100;
}

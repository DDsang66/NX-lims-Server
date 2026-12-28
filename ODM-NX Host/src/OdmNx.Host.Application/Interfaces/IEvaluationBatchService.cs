using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>Host 批量求值应用服务：薄信封循环执行独立单条求值并保留逐项结果。</summary>
public interface IEvaluationBatchService
{
    /// <summary>
    /// 执行一批相互独立的求值请求。
    /// 批次级问题（空批次、超限、重复/缺失 itemKey、版本错误）返回 Result.Fail；
    /// 单条请求错误与求值错误进入对应 item 的 error，不阻断后续条目。
    /// </summary>
    Task<Result<EvaluationBatchResultV1>> EvaluateAsync(
        EvaluationBatchRequestV1 request,
        CancellationToken cancellationToken = default);
}

using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxAdapter
{
    /// <summary>
    /// 适配器内部传输边界：入参与出参均使用 Host P8-07 外部交换契约，
    /// 进程内实现调用 Host Application，未来可替换为 HttpClient 实现。
    /// </summary>
    internal interface IOdmNxEvaluationTransport
    {
        Task<Result<EvaluationExchangeResultV1>> EvaluateAsync(
            EvaluationExchangeRequestV1 request,
            CancellationToken cancellationToken = default);
    }
}

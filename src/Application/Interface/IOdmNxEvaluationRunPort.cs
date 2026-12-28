using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface
{
    /// <summary>旧 Web Shell 的运行记录查询/回放/重评估端口。</summary>
    public interface IOdmNxEvaluationRunPort
    {
        Task<Result<OdmNxRunQueryView>> QueryAsync(
            OdmNxRunQueryRequest request,
            CancellationToken ct = default);

        Task<Result<OdmNxRunRecordView>> GetRecordAsync(Guid runId, CancellationToken ct = default);

        Task<Result<string>> GetResultExchangeJsonAsync(Guid runId, CancellationToken ct = default);

        Task<Result<OdmNxReplayView>> ReplayAsync(Guid runId, CancellationToken ct = default);

        Task<Result<string>> ReevaluateWithCurrentConfigExchangeJsonAsync(
            Guid runId,
            CancellationToken ct = default);
    }
}

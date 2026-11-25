using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;

/// <summary>MMT 修正系数配置 + 校准指令生成。</summary>
public interface IMmtCalibrationAppService
{
    /// <summary>读当前修正系数。</summary>
    Task<Result<MmtConfigDto>> GetConfigAsync(CancellationToken ct);

    /// <summary>覆盖保存修正系数（只影响之后的新测试, 历史记录用各自快照）。</summary>
    Task<Result<MmtConfigDto>> SaveConfigAsync(MmtConfigSaveDto dto, CancellationToken ct);

    /// <summary>按校准模式生成下发给仪器的 14 字节指令帧（纯函数, 不发送）。</summary>
    Result<MmtCalibrateResultDto> BuildCalibrateCommand(MmtCalibrateRequestDto dto);
}

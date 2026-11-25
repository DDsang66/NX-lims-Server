using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.MmtContext;
using NX_lims_Softlines_Command_System.src.Application.Interface.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.MmtContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Domain.Share.Interface;

namespace NX_lims_Softlines_Command_System.src.Application.Service.MmtContext;

/// <summary>
/// MMT 修正系数配置 + 校准指令。
///
/// 修正系数是单行配置, 只影响之后的新测试（历史记录用 mmt_test 上的快照）。
/// 校准指令只生成 14 字节帧, 串口由前端写；coefficient 模式不会顺手保存配置,
/// 需要保存请再调 PUT api/Mmt/config（与 AATCC 201 "先存库再下发"的约定一致）。
/// </summary>
public class MmtCalibrationAppService : IMmtCalibrationAppService, IScopedDependency
{
    // 主机 → 仪器指令码（原软件 MainWindow.cs）
    private const byte CmdSpeedCorrection = 0x52;
    private const byte CmdZeroCorrection = 0x53;
    private const byte CmdChannelCorrection = 0x54;
    private const byte CmdCoefficients = 0x56;

    private const byte FrameHead = 0xB4;
    private const byte FrameTail = 0x16;
    private const int FrameLength = 14;

    private readonly IMmtCalibrationConfigRepository _repo;
    private readonly IUnitOfWork _unitOfWork;

    public MmtCalibrationAppService(IMmtCalibrationConfigRepository repo, IUnitOfWork unitOfWork)
    {
        _repo = repo;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<MmtConfigDto>> GetConfigAsync(CancellationToken ct)
    {
        var config = await _repo.GetAsync(ct);
        return config == null
            ? Result<MmtConfigDto>.Fail("未找到 MMT 修正系数配置，请先执行 Scripts/CreateMmtContext.sql 初始化")
            : Result<MmtConfigDto>.Ok(ToDto(config));
    }

    public async Task<Result<MmtConfigDto>> SaveConfigAsync(MmtConfigSaveDto dto, CancellationToken ct)
    {
        if (dto == null)
            return Result<MmtConfigDto>.Fail("校准参数不能为空");
        if (dto.TopCoefficient <= 0 || dto.BottomCoefficient <= 0)
            return Result<MmtConfigDto>.Fail("修正系数必须大于 0");

        var existing = await _repo.GetAsync(ct);
        if (existing != null)
        {
            existing.Update(dto.TopCoefficient, dto.BottomCoefficient, dto.UpdatedBy);
            await _repo.UpsertAsync(existing, ct);
        }
        else
        {
            var created = MmtCalibrationConfig.Create(
                new MmtCalibrationConfigId(Guid.NewGuid()),
                dto.TopCoefficient,
                dto.BottomCoefficient,
                dto.UpdatedBy);
            await _repo.UpsertAsync(created, ct);
        }

        await _unitOfWork.SaveChangesAsync(ct);

        var saved = await _repo.GetAsync(ct);
        return saved == null
            ? Result<MmtConfigDto>.Fail("保存失败：未读到刚写入的修正系数")
            : Result<MmtConfigDto>.Ok(ToDto(saved));
    }

    public Result<MmtCalibrateResultDto> BuildCalibrateCommand(MmtCalibrateRequestDto dto)
    {
        if (dto == null || string.IsNullOrWhiteSpace(dto.Mode))
            return Result<MmtCalibrateResultDto>.Fail("校准模式不能为空");

        byte command;
        byte[] payload;
        var mode = dto.Mode.Trim().ToLowerInvariant();

        switch (mode)
        {
            case "speed":
                if (dto.Speed is null or < 0 or > 65535)
                    return Result<MmtCalibrateResultDto>.Fail("转速校正值必须在 0–65535 之间");
                var speed = dto.Speed.Value;
                payload = new[] { (byte)1, (byte)(speed >> 8), (byte)(speed & 0xFF) };
                command = CmdSpeedCorrection;
                break;

            case "zero":
                payload = Array.Empty<byte>();
                command = CmdZeroCorrection;
                break;

            case "channel":
                payload = Array.Empty<byte>();
                command = CmdChannelCorrection;
                break;

            case "coefficient":
                var top = dto.TopCoefficient;
                var bottom = dto.BottomCoefficient;
                if (top is null || bottom is null)
                    return Result<MmtCalibrateResultDto>.Fail("修正系数下发需要同时提供上下表面系数");
                if (top is <= 0 or > 2.55 || bottom is <= 0 or > 2.55)
                    return Result<MmtCalibrateResultDto>.Fail("修正系数必须在 0–2.55 之间（帧里 ×100 只占一个字节）");

                payload = new[]
                {
                    (byte)1,
                    (byte)Math.Round(top.Value * 100, MidpointRounding.AwayFromZero),
                    (byte)Math.Round(bottom.Value * 100, MidpointRounding.AwayFromZero)
                };
                command = CmdCoefficients;
                break;

            default:
                return Result<MmtCalibrateResultDto>.Fail("未知校准模式，可选：speed / zero / channel / coefficient");
        }

        var frame = BuildFrame(command, payload);

        return Result<MmtCalibrateResultDto>.Ok(new MmtCalibrateResultDto
        {
            Mode = mode,
            Hex = Convert.ToHexString(frame),
            Bytes = frame.Select(b => (int)b).ToArray()
        });
    }

    /// <summary>14 字节帧：B4 | cmd | len | payload | checksum | 16 | 0…（checksum = 前面所有字节和 % 256）。</summary>
    private static byte[] BuildFrame(byte command, IReadOnlyList<byte> payload)
    {
        var frame = new byte[FrameLength];
        frame[0] = FrameHead;
        frame[1] = command;
        frame[2] = (byte)payload.Count;

        for (var i = 0; i < payload.Count; i++)
            frame[3 + i] = payload[i];

        var checksum = 0;
        for (var i = 0; i < 3 + payload.Count; i++)
            checksum += frame[i];

        frame[3 + payload.Count] = (byte)(checksum & 0xFF);
        frame[4 + payload.Count] = FrameTail;

        return frame;
    }

    private static MmtConfigDto ToDto(MmtCalibrationConfig config) => new()
    {
        TopCoefficient = config.TopCoefficient,
        BottomCoefficient = config.BottomCoefficient,
        UpdatedAt = config.UpdatedAt,
        UpdatedBy = config.UpdatedBy
    };
}

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.ValueObj;

/// <summary>
/// 曲线上一个采样点（与原软件 File{N} 表一行对应）。
/// 放在领域层是因为仓储的批量写入接口也要用它 —— 基础设施不能反向依赖应用服务。
/// </summary>
public readonly record struct MmtCurveSample(
    double TimeSec,
    double R1,
    double R2,
    double R3,
    double R4,
    double R5,
    double R6,
    double Radius);

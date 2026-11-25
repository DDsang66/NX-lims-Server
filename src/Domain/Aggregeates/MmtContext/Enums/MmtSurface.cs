namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.MmtContext.Enums;

/// <summary>MMT 测试的两个表面（对应原始表 TB 列）。</summary>
public enum MmtSurface : byte
{
    /// <summary>浸水面 / 上表面（原 TB=0）</summary>
    Top = 0,

    /// <summary>渗水面 / 下表面（原 TB=1）</summary>
    Bottom = 1
}

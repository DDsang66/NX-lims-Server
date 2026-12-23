namespace NX_lims_Softlines_Command_System.src.Domain.Contract.Util
{
    /// <summary>DIM_001 单行原始测量值（Original / After Wash，单位 cm）。</summary>
    public sealed record Dim001RowInput(
        string RowLabel,
        decimal? Original,
        decimal? AfterWash);

    /// <summary>DIM_001 单个样本块的原始测量值（Warp / Weft 各若干行）。</summary>
    public sealed record Dim001SampleInput(
        int SampleIndex,
        string SampleName,
        IReadOnlyList<Dim001RowInput> WarpRows,
        IReadOnlyList<Dim001RowInput> WeftRows);

    /// <summary>DIM_001 单行计算结果。</summary>
    public sealed record Dim001RowResult(
        string RowLabel,
        decimal? ShrinkageValue,
        string? ShrinkageText);

    /// <summary>DIM_001 单个样本块的计算结果。</summary>
    public sealed record Dim001SampleResult(
        int SampleIndex,
        string SampleName,
        IReadOnlyList<Dim001RowResult> WarpRows,
        IReadOnlyList<Dim001RowResult> WeftRows,
        decimal? WarpAverageValue,
        string? WarpAverageText,
        decimal? WeftAverageValue,
        string? WeftAverageText);
}

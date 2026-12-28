namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration
{
    /// <summary>旧业务参数计算路由模式视图。</summary>
    public sealed record OdmNxLegacyEvaluationModeView(string Mode);

    /// <summary>旧检测单测点求值结果（用于验证旧 CheckListItem / ConditionPool → Host port 链路）。</summary>
    public sealed record OdmNxLegacyEvaluationSampleView(
        string TestPoint,
        Guid? ConditionPoolId,
        bool Success,
        string? ErrorCode,
        string? Error,
        IReadOnlyDictionary<string, object?> Parameters);

    /// <summary>旧检测单项求值结果。</summary>
    public sealed record OdmNxLegacyEvaluationItemView(
        Guid ItemId,
        string? TestItemId,
        IReadOnlyList<string> StandardIds,
        IReadOnlyList<OdmNxLegacyEvaluationSampleView> Samples);

    /// <summary>旧检测单整单求值结果。</summary>
    public sealed record OdmNxLegacyEvaluationCheckListView(
        Guid CheckListId,
        string Channel,
        IReadOnlyList<OdmNxLegacyEvaluationItemView> Items);
}

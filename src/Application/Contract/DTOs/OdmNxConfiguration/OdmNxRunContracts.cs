namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration
{
    public sealed record OdmNxRunQueryRequest(
        string? TestItemId = null,
        string? BuyerId = null,
        string? ExternalReference = null,
        string? Outcome = null,
        string? ValidationStatus = null,
        bool? RequiresManualReview = null,
        DateTime? FromEvaluatedAtUtc = null,
        DateTime? ToEvaluatedAtUtc = null,
        int Limit = 50,
        int Offset = 0);

    public sealed record OdmNxRunSummaryView(
        Guid RunId,
        string TestItemId,
        string? BuyerId,
        string Outcome,
        string ValidationStatus,
        bool RequiresManualReview,
        string? ExternalReference,
        bool TraceTruncated,
        DateTime EvaluatedAtUtc,
        DateTime StoredAtUtc);

    public sealed record OdmNxRunQueryView(
        IReadOnlyList<OdmNxRunSummaryView> Items,
        int TotalCount);

    public sealed record OdmNxRunRecordView(
        Guid RunId,
        string TestItemId,
        string? BuyerId,
        IReadOnlyList<string> StandardIds,
        string Outcome,
        string ValidationStatus,
        bool RequiresManualReview,
        string? ExternalReference,
        string RecordVersion,
        bool TraceTruncated,
        DateTime EvaluatedAtUtc,
        DateTime StoredAtUtc);

    public sealed record OdmNxReplayDifferenceView(
        string Category,
        string Path,
        string? StoredValue,
        string? ReplayedValue,
        string? Message);

    public sealed record OdmNxReplayView(
        Guid RunId,
        bool IsMatch,
        bool TraceTruncated,
        IReadOnlyList<OdmNxReplayDifferenceView> Differences,
        string ReplayedExchangeJson);
}

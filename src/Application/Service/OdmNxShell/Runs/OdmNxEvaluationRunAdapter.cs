using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;
using OdmNx.Host.Application.Interfaces;
using HostEnums = OdmNx.Host.Domain.Enums;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Runs
{
    /// <summary>旧 Web Shell 的运行记录端口 Adapter：调用 Host IEvaluationRunService 并映射旧侧 DTO。</summary>
    internal sealed class OdmNxEvaluationRunAdapter : IOdmNxEvaluationRunPort
    {
        private readonly IEvaluationRunService _runService;

        public OdmNxEvaluationRunAdapter(IEvaluationRunService runService)
        {
            _runService = runService ?? throw new ArgumentNullException(nameof(runService));
        }

        public async Task<OldShare.Result<OdmNxRunQueryView>> QueryAsync(
            OdmNxRunQueryRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return OldShare.Result<OdmNxRunQueryView>.Fail(
                    "Run query request is required.",
                    HostErrorCodes.InvalidRequest);

            EvaluationOutcome? outcome = null;
            if (!string.IsNullOrWhiteSpace(request.Outcome))
            {
                if (!TryParseEnum<EvaluationOutcome>(request.Outcome, out var value))
                    return InvalidEnum<OdmNxRunQueryView>("outcome", request.Outcome);
                outcome = value;
            }

            ValidationStatus? validationStatus = null;
            if (!string.IsNullOrWhiteSpace(request.ValidationStatus))
            {
                if (!TryParseEnum<ValidationStatus>(request.ValidationStatus, out var value))
                    return InvalidEnum<OdmNxRunQueryView>("validation status", request.ValidationStatus);
                validationStatus = value;
            }

            var result = await _runService.QueryAsync(new EvaluationRunQuery(
                request.TestItemId,
                request.BuyerId,
                request.ExternalReference,
                outcome,
                validationStatus,
                request.RequiresManualReview,
                request.FromEvaluatedAtUtc,
                request.ToEvaluatedAtUtc,
                request.Limit,
                request.Offset), ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRunQueryView>(result.Error!);

            var query = result.Value!;
            return OldShare.Result<OdmNxRunQueryView>.Ok(new OdmNxRunQueryView(
                query.Items.Select(MapSummary).ToArray(),
                query.TotalCount));
        }

        public async Task<OldShare.Result<OdmNxRunRecordView>> GetRecordAsync(
            Guid runId,
            CancellationToken ct = default)
        {
            var result = await _runService.GetRecordAsync(runId, ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxRunRecordView>(result.Error!);

            var record = result.Value!;
            return OldShare.Result<OdmNxRunRecordView>.Ok(new OdmNxRunRecordView(
                record.RunId,
                record.TestItemId,
                record.BuyerId,
                record.StandardIds,
                record.Outcome.ToString(),
                record.ValidationStatus.ToString(),
                record.RequiresManualReview,
                record.ExternalReference,
                record.RecordVersion,
                record.TraceTruncated,
                record.EvaluatedAtUtc,
                record.StoredAtUtc));
        }

        public async Task<OldShare.Result<string>> GetResultExchangeJsonAsync(
            Guid runId,
            CancellationToken ct = default)
        {
            var result = await _runService.GetResultAsync(runId, ct);
            if (result.IsFailure)
                return ToOldFailure<string>(result.Error!);

            return OldShare.Result<string>.Ok(EvaluationExchangeJson.SerializeSuccess(result.Value!));
        }

        public async Task<OldShare.Result<OdmNxReplayView>> ReplayAsync(
            Guid runId,
            CancellationToken ct = default)
        {
            var result = await _runService.ReplayAsync(runId, ct);
            if (result.IsFailure)
                return ToOldFailure<OdmNxReplayView>(result.Error!);

            var replay = result.Value!;
            return OldShare.Result<OdmNxReplayView>.Ok(new OdmNxReplayView(
                replay.RunId,
                replay.IsMatch,
                replay.TraceTruncated,
                replay.Differences.Select(diff => new OdmNxReplayDifferenceView(
                    diff.Category,
                    diff.Path,
                    diff.StoredValue,
                    diff.ReplayedValue,
                    diff.Message)).ToArray(),
                EvaluationExchangeJson.SerializeSuccess(replay.Replayed)));
        }

        public async Task<OldShare.Result<string>> ReevaluateWithCurrentConfigExchangeJsonAsync(
            Guid runId,
            CancellationToken ct = default)
        {
            var result = await _runService.ReevaluateWithCurrentConfigAsync(runId, ct);
            if (result.IsFailure)
                return ToOldFailure<string>(result.Error!);

            return OldShare.Result<string>.Ok(EvaluationExchangeJson.SerializeSuccess(result.Value!));
        }

        private static OdmNxRunSummaryView MapSummary(EvaluationRunSummary summary)
            => new(
                summary.RunId,
                summary.TestItemId,
                summary.BuyerId,
                summary.Outcome.ToString(),
                summary.ValidationStatus.ToString(),
                summary.RequiresManualReview,
                summary.ExternalReference,
                summary.TraceTruncated,
                summary.EvaluatedAtUtc,
                summary.StoredAtUtc);

        private static OldShare.Result<T> ToOldFailure<T>(ApplicationError error)
            => OldShare.Result<T>.Fail(error.Message, error.Code, error.Details);

        private static OldShare.Result<T> InvalidEnum<T>(string field, string? value)
            => OldShare.Result<T>.Fail(
                $"Unsupported {field} '{value}'.",
                HostErrorCodes.InvalidRequest);

        private static bool TryParseEnum<TEnum>(string? raw, out TEnum value)
            where TEnum : struct, Enum
        {
            value = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            return Enum.TryParse(raw.Trim(), true, out value) && Enum.IsDefined(value);
        }
    }
}

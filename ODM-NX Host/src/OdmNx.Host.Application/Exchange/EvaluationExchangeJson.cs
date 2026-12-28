using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Services;
using OdmNx.ParamEngine.Core.Evaluation;

namespace OdmNx.Host.Application.Exchange;

/// <summary>
/// Host 外部交换协议 v1 的 JSON 编解码器：Web camelCase、枚举字符串、
/// 未知字段忽略、object 值归一化，并校验 contractVersion。
/// </summary>
public static class EvaluationExchangeJson
{
    /// <summary>外部协议 JSON 配置。</summary>
    public static JsonSerializerOptions Options { get; } = new(EvaluationRunJson.Options);

    /// <summary>内部请求 → 外部请求 JSON。</summary>
    public static string SerializeRequest(EvaluationRequest request)
        => JsonSerializer.Serialize(EvaluationExchangeMapper.ToExternal(request), Options);

    /// <summary>外部请求 JSON → 内部请求，校验 contractVersion 与 traceLevel。</summary>
    public static Result<EvaluationRequest> DeserializeRequest(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationRequest>.Fail(HostErrorCodes.InvalidRequest, "Evaluation exchange request JSON must not be empty.");

        EvaluationExchangeRequestV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationExchangeRequestV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationRequest>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation exchange request JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<EvaluationRequest>.Fail(HostErrorCodes.InvalidRequest, "Evaluation exchange request deserialized to null.");

        return ToInternalRequest(dto);
    }

    /// <summary>校验外部请求 DTO 并转换为内部 EvaluationRequest（不经过 JSON 序列化）。</summary>
    public static Result<EvaluationRequest> ToInternalRequest(EvaluationExchangeRequestV1 request)
    {
        if (request is null)
            return Result<EvaluationRequest>.Fail(HostErrorCodes.InvalidRequest, "Evaluation exchange request is required.");

        if (!string.Equals(
                request.ContractVersion?.Trim(),
                HostEvaluationExchangeContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationRequest>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation exchange contractVersion '{request.ContractVersion}'; expected '{HostEvaluationExchangeContract.CurrentVersion}'.");
        }

        if (!Enum.TryParse<EvaluationTraceLevel>(request.TraceLevel?.Trim(), true, out var traceLevel) ||
            !Enum.IsDefined(traceLevel))
        {
            return Result<EvaluationRequest>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported traceLevel '{request.TraceLevel}'; expected 'None' or 'Rules'.");
        }

        return Result<EvaluationRequest>.Ok(EvaluationExchangeMapper.ToInternal(request, traceLevel));
    }

    /// <summary>内部结果 → 成功响应信封 JSON。</summary>
    public static string SerializeSuccess(EvaluationRunResult result)
        => JsonSerializer.Serialize(EvaluationExchangeMapper.ToSuccessResponse(result), Options);

    /// <summary>成功响应 JSON → 外部结果 DTO。</summary>
    public static Result<EvaluationExchangeResultV1> DeserializeSuccess(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationExchangeResultV1>.Fail(HostErrorCodes.InvalidRequest, "Evaluation exchange response JSON must not be empty.");

        EvaluationExchangeSuccessResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationExchangeSuccessResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationExchangeResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation exchange response JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<EvaluationExchangeResultV1>.Fail(HostErrorCodes.InvalidRequest, "Evaluation exchange response deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationExchangeContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationExchangeResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation exchange contractVersion '{dto.ContractVersion}'.");
        }

        if (!dto.Success)
            return Result<EvaluationExchangeResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation exchange response is not a success envelope.");

        return Result<EvaluationExchangeResultV1>.Ok(dto.Data);
    }

    /// <summary>应用错误 → 失败响应信封 JSON。</summary>
    public static string SerializeError(ApplicationError error)
        => JsonSerializer.Serialize(EvaluationExchangeMapper.ToErrorResponse(error), Options);

    /// <summary>失败响应 JSON → 外部错误 DTO。</summary>
    public static Result<EvaluationExchangeErrorV1> DeserializeError(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationExchangeErrorV1>.Fail(HostErrorCodes.InvalidRequest, "Evaluation exchange error JSON must not be empty.");

        EvaluationExchangeErrorResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationExchangeErrorResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation exchange error JSON: {ex.Message}");
        }

        if (dto is null || dto.Success)
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation exchange error envelope is invalid.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationExchangeContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation exchange contractVersion '{dto.ContractVersion}'.");
        }

        return Result<EvaluationExchangeErrorV1>.Ok(dto.Error);
    }
}

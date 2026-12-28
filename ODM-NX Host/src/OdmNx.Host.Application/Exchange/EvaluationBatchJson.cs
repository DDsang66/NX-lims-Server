using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Services;

namespace OdmNx.Host.Application.Exchange;

/// <summary>
/// Host 批量求值交换协议 v1 的 JSON 编解码器：
/// 复用 P8-07 Exchange 的 camelCase、枚举字符串、object 值归一化与未知字段忽略规则。
/// </summary>
public static class EvaluationBatchJson
{
    /// <summary>批量协议 JSON 配置。</summary>
    public static JsonSerializerOptions Options { get; } = new(EvaluationRunJson.Options);

    /// <summary>序列化批量求值请求。</summary>
    public static string SerializeRequest(EvaluationBatchRequestV1 request)
        => JsonSerializer.Serialize(request, Options);

    /// <summary>反序列化批量求值请求并校验外层 contractVersion。</summary>
    public static Result<EvaluationBatchRequestV1> DeserializeRequest(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationBatchRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch request JSON must not be empty.");

        EvaluationBatchRequestV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationBatchRequestV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationBatchRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation batch request JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<EvaluationBatchRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch request deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationBatchContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationBatchRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation batch contractVersion '{dto.ContractVersion}'; expected '{HostEvaluationBatchContract.CurrentVersion}'.");
        }

        return Result<EvaluationBatchRequestV1>.Ok(dto);
    }

    /// <summary>序列化批量成功响应信封。</summary>
    public static string SerializeSuccess(EvaluationBatchResultV1 result)
        => JsonSerializer.Serialize(new EvaluationBatchSuccessResponseV1
        {
            ContractVersion = HostEvaluationBatchContract.CurrentVersion,
            Success = true,
            Data = result
        }, Options);

    /// <summary>反序列化批量成功响应信封并校验 contractVersion。</summary>
    public static Result<EvaluationBatchResultV1> DeserializeSuccess(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationBatchResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch response JSON must not be empty.");

        EvaluationBatchSuccessResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationBatchSuccessResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationBatchResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation batch response JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<EvaluationBatchResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch response deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationBatchContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationBatchResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation batch contractVersion '{dto.ContractVersion}'.");
        }

        if (!dto.Success)
            return Result<EvaluationBatchResultV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch response is not a success envelope.");

        return Result<EvaluationBatchResultV1>.Ok(dto.Data);
    }

    /// <summary>序列化批量失败响应信封。</summary>
    public static string SerializeError(ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return JsonSerializer.Serialize(new EvaluationBatchErrorResponseV1
        {
            ContractVersion = HostEvaluationBatchContract.CurrentVersion,
            Success = false,
            Error = new EvaluationExchangeErrorV1(error.Code, error.Message, error.Details.ToArray())
        }, Options);
    }

    /// <summary>反序列化批量失败响应信封并校验 contractVersion。</summary>
    public static Result<EvaluationExchangeErrorV1> DeserializeError(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch error JSON must not be empty.");

        EvaluationBatchErrorResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationBatchErrorResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation batch error JSON: {ex.Message}");
        }

        if (dto is null || dto.Success)
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation batch error envelope is invalid.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationBatchContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation batch contractVersion '{dto.ContractVersion}'.");
        }

        return Result<EvaluationExchangeErrorV1>.Ok(dto.Error);
    }
}

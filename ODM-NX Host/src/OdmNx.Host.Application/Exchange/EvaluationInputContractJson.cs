using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Services;

namespace OdmNx.Host.Application.Exchange;

/// <summary>Host 输入契约 v1 的 JSON 编解码器。</summary>
public static class EvaluationInputContractJson
{
    /// <summary>输入契约 JSON 配置。</summary>
    public static JsonSerializerOptions Options { get; } = new(EvaluationRunJson.Options);

    /// <summary>序列化输入契约请求。</summary>
    public static string SerializeRequest(EvaluationInputContractRequestV1 request)
        => JsonSerializer.Serialize(request, Options);

    /// <summary>反序列化输入契约请求并校验 contractVersion。</summary>
    public static Result<EvaluationInputContractRequestV1> DeserializeRequest(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract request JSON must not be empty.");

        EvaluationInputContractRequestV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationInputContractRequestV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation input contract request JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<EvaluationInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract request deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation input contract contractVersion '{dto.ContractVersion}'; expected '{HostEvaluationInputContract.CurrentVersion}'.");
        }

        return Result<EvaluationInputContractRequestV1>.Ok(dto);
    }

    /// <summary>序列化成功响应信封。</summary>
    public static string SerializeSuccess(EvaluationInputContractV1 contract)
        => JsonSerializer.Serialize(new EvaluationInputContractSuccessResponseV1
        {
            ContractVersion = HostEvaluationInputContract.CurrentVersion,
            Success = true,
            Data = contract
        }, Options);

    /// <summary>反序列化成功响应信封。</summary>
    public static Result<EvaluationInputContractV1> DeserializeSuccess(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract response JSON must not be empty.");

        EvaluationInputContractSuccessResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationInputContractSuccessResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation input contract response JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract response deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation input contract contractVersion '{dto.ContractVersion}'.");
        }

        if (!dto.Success)
            return Result<EvaluationInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract response is not a success envelope.");

        return Result<EvaluationInputContractV1>.Ok(dto.Data);
    }

    /// <summary>序列化失败响应信封。</summary>
    public static string SerializeError(ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return JsonSerializer.Serialize(new EvaluationInputContractErrorResponseV1
        {
            ContractVersion = HostEvaluationInputContract.CurrentVersion,
            Success = false,
            Error = new EvaluationExchangeErrorV1(error.Code, error.Message, error.Details.ToArray())
        }, Options);
    }

    /// <summary>反序列化失败响应信封。</summary>
    public static Result<EvaluationExchangeErrorV1> DeserializeError(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract error JSON must not be empty.");

        EvaluationInputContractErrorResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<EvaluationInputContractErrorResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid evaluation input contract error JSON: {ex.Message}");
        }

        if (dto is null || dto.Success)
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Evaluation input contract error envelope is invalid.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostEvaluationInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported evaluation input contract contractVersion '{dto.ContractVersion}'.");
        }

        return Result<EvaluationExchangeErrorV1>.Ok(dto.Error);
    }
}

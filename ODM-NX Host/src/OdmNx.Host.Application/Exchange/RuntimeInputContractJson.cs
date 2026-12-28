using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Services;

namespace OdmNx.Host.Application.Exchange;

/// <summary>Host 运行时输入契约 v1 的 JSON 编解码器。</summary>
public static class RuntimeInputContractJson
{
    /// <summary>运行时输入契约 JSON 配置。</summary>
    public static JsonSerializerOptions Options { get; } = new(EvaluationRunJson.Options);

    /// <summary>序列化请求。</summary>
    public static string SerializeRequest(RuntimeInputContractRequestV1 request)
        => JsonSerializer.Serialize(request, Options);

    /// <summary>反序列化请求并校验 contractVersion。</summary>
    public static Result<RuntimeInputContractRequestV1> DeserializeRequest(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<RuntimeInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Runtime input contract request JSON must not be empty.");

        RuntimeInputContractRequestV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RuntimeInputContractRequestV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<RuntimeInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid runtime input contract request JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<RuntimeInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Runtime input contract request deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostRuntimeInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<RuntimeInputContractRequestV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported runtime input contract contractVersion '{dto.ContractVersion}'; expected '{HostRuntimeInputContract.CurrentVersion}'.");
        }

        return Result<RuntimeInputContractRequestV1>.Ok(dto);
    }

    /// <summary>序列化成功响应信封。</summary>
    public static string SerializeSuccess(RuntimeInputContractV1 contract)
        => JsonSerializer.Serialize(new RuntimeInputContractSuccessResponseV1
        {
            ContractVersion = HostRuntimeInputContract.CurrentVersion,
            Success = true,
            Data = contract
        }, Options);

    /// <summary>反序列化成功响应信封。</summary>
    public static Result<RuntimeInputContractV1> DeserializeSuccess(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return Result<RuntimeInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Runtime input contract response JSON must not be empty.");

        RuntimeInputContractSuccessResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RuntimeInputContractSuccessResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<RuntimeInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid runtime input contract response JSON: {ex.Message}");
        }

        if (dto is null)
            return Result<RuntimeInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Runtime input contract response deserialized to null.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostRuntimeInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<RuntimeInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported runtime input contract contractVersion '{dto.ContractVersion}'.");
        }

        if (!dto.Success)
            return Result<RuntimeInputContractV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Runtime input contract response is not a success envelope.");

        return Result<RuntimeInputContractV1>.Ok(dto.Data);
    }

    /// <summary>序列化失败响应信封。</summary>
    public static string SerializeError(ApplicationError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return JsonSerializer.Serialize(new RuntimeInputContractErrorResponseV1
        {
            ContractVersion = HostRuntimeInputContract.CurrentVersion,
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
                "Runtime input contract error JSON must not be empty.");

        RuntimeInputContractErrorResponseV1? dto;
        try
        {
            dto = JsonSerializer.Deserialize<RuntimeInputContractErrorResponseV1>(json, Options);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Invalid runtime input contract error JSON: {ex.Message}");
        }

        if (dto is null || dto.Success)
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                "Runtime input contract error envelope is invalid.");

        if (!string.Equals(
                dto.ContractVersion?.Trim(),
                HostRuntimeInputContract.CurrentVersion,
                StringComparison.Ordinal))
        {
            return Result<EvaluationExchangeErrorV1>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Unsupported runtime input contract contractVersion '{dto.ContractVersion}'.");
        }

        return Result<EvaluationExchangeErrorV1>.Ok(dto.Error);
    }
}

using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 作用域参数贡献引用校验：确保引用的 ParamDefinition 存在且为 Active。
/// </summary>
internal static class ParameterReferenceValidation
{
    /// <summary>
    /// 校验参数定义引用；合法返回 null，否则返回相应 <see cref="ApplicationError"/>。
    /// </summary>
    public static async Task<ApplicationError?> ValidateActiveParameterAsync(
        IParamDefinitionRepository paramDefinitions,
        string paramName,
        CancellationToken cancellationToken)
    {
        var normalized = paramName?.Trim() ?? string.Empty;
        if (normalized.Length == 0)
            return new ApplicationError(HostErrorCodes.DomainRuleViolation, "Parameter name must not be empty.");

        var definition = await paramDefinitions.GetByNameAsync(normalized, cancellationToken);
        if (definition is null)
        {
            return new ApplicationError(
                HostErrorCodes.NotFound,
                $"Parameter definition '{normalized}' was not found.");
        }

        if (!definition.IsActive)
        {
            return new ApplicationError(
                HostErrorCodes.DomainRuleViolation,
                $"Parameter definition '{normalized}' is not active (status: {definition.Status}).");
        }

        return null;
    }
}

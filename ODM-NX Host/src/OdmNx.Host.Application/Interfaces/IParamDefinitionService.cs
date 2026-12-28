using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 参数定义目录应用服务端口。
/// </summary>
public interface IParamDefinitionService
{
    /// <summary>创建参数定义（初始 Draft）。</summary>
    Task<Result<ParamDefinitionDto>> CreateAsync(
        CreateParamDefinitionCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新参数定义元数据（已废弃定义不可更新）。</summary>
    Task<Result<ParamDefinitionDto>> UpdateAsync(
        string paramName,
        UpdateParamDefinitionCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>启用参数定义。</summary>
    Task<Result<ParamDefinitionDto>> ActivateAsync(
        string paramName,
        CancellationToken cancellationToken = default);

    /// <summary>废弃参数定义。</summary>
    Task<Result<ParamDefinitionDto>> DeprecateAsync(
        string paramName,
        CancellationToken cancellationToken = default);

    /// <summary>按参数名查询参数定义。</summary>
    Task<Result<ParamDefinitionDto>> GetAsync(
        string paramName,
        CancellationToken cancellationToken = default);

    /// <summary>查询全部参数定义。</summary>
    Task<Result<IReadOnlyList<ParamDefinitionDto>>> ListAsync(
        CancellationToken cancellationToken = default);
}

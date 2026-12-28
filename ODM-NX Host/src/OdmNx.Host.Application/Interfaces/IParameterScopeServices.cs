using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>标准作用域应用服务端口。</summary>
public interface IStandardService
{
    /// <summary>创建标准。</summary>
    Task<Result<StandardDto>> CreateAsync(CreateStandardCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新标准基本信息与能力集合。</summary>
    Task<Result<StandardDto>> UpdateAsync(UpdateStandardCommand command, CancellationToken cancellationToken = default);

    /// <summary>变更标准状态。</summary>
    Task<Result<StandardDto>> ChangeStatusAsync(string standardId, ScopeStatus status, CancellationToken cancellationToken = default);

    /// <summary>查询标准。</summary>
    Task<Result<StandardDto>> GetAsync(string standardId, CancellationToken cancellationToken = default);

    /// <summary>新增或更新标准参数贡献声明（校验引用参数存在且 Active）。</summary>
    Task<Result<StandardDto>> SetContributionAsync(SetStandardContributionCommand command, CancellationToken cancellationToken = default);

    /// <summary>移除标准参数贡献声明。</summary>
    Task<Result<StandardDto>> RemoveContributionAsync(string standardId, string paramName, CancellationToken cancellationToken = default);

    /// <summary>查询全部标准。</summary>
    Task<Result<IReadOnlyList<StandardDto>>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>标准族作用域应用服务端口。</summary>
public interface IStandardFamilyService
{
    /// <summary>创建标准族。</summary>
    Task<Result<StandardFamilyDto>> CreateAsync(CreateStandardFamilyCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新标准族基本信息与能力集合。</summary>
    Task<Result<StandardFamilyDto>> UpdateAsync(UpdateStandardFamilyCommand command, CancellationToken cancellationToken = default);

    /// <summary>变更标准族状态。</summary>
    Task<Result<StandardFamilyDto>> ChangeStatusAsync(string familyId, ScopeStatus status, CancellationToken cancellationToken = default);

    /// <summary>查询标准族。</summary>
    Task<Result<StandardFamilyDto>> GetAsync(string familyId, CancellationToken cancellationToken = default);

    /// <summary>新增或更新标准族参数贡献声明（校验引用参数存在且 Active）。</summary>
    Task<Result<StandardFamilyDto>> SetContributionAsync(SetStandardFamilyContributionCommand command, CancellationToken cancellationToken = default);

    /// <summary>移除标准族参数贡献声明。</summary>
    Task<Result<StandardFamilyDto>> RemoveContributionAsync(string familyId, string paramName, CancellationToken cancellationToken = default);

    /// <summary>查询全部标准族。</summary>
    Task<Result<IReadOnlyList<StandardFamilyDto>>> ListAsync(CancellationToken cancellationToken = default);
}

/// <summary>设备/程序配置作用域应用服务端口。</summary>
public interface IProcedureProfileService
{
    /// <summary>创建设备/程序配置。</summary>
    Task<Result<ProcedureProfileDto>> CreateAsync(CreateProcedureProfileCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新设备/程序配置基本信息与能力集合。</summary>
    Task<Result<ProcedureProfileDto>> UpdateAsync(UpdateProcedureProfileCommand command, CancellationToken cancellationToken = default);

    /// <summary>变更配置状态。</summary>
    Task<Result<ProcedureProfileDto>> ChangeStatusAsync(string profileId, ScopeStatus status, CancellationToken cancellationToken = default);

    /// <summary>查询设备/程序配置。</summary>
    Task<Result<ProcedureProfileDto>> GetAsync(string profileId, CancellationToken cancellationToken = default);

    /// <summary>新增或更新设备/程序配置参数贡献声明（校验引用参数存在且 Active）。</summary>
    Task<Result<ProcedureProfileDto>> SetContributionAsync(SetProcedureProfileContributionCommand command, CancellationToken cancellationToken = default);

    /// <summary>移除设备/程序配置参数贡献声明。</summary>
    Task<Result<ProcedureProfileDto>> RemoveContributionAsync(string profileId, string paramName, CancellationToken cancellationToken = default);

    /// <summary>查询全部设备/程序配置。</summary>
    Task<Result<IReadOnlyList<ProcedureProfileDto>>> ListAsync(CancellationToken cancellationToken = default);
}

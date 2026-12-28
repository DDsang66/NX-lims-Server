using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>规则集发布应用服务端口。</summary>
public interface IRuleSetPublicationService
{
    /// <summary>创建规则集发布草稿并执行 Core 静态校验。</summary>
    Task<Result<RuleSetPublicationDto>> CreateAsync(
        CreateRuleSetPublicationCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新草稿内容（重新执行 Core 静态校验）。</summary>
    Task<Result<RuleSetPublicationDto>> UpdateContentAsync(
        UpdateRuleSetPublicationContentCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>发布草稿。</summary>
    Task<Result<RuleSetPublicationDto>> PublishAsync(
        RuleSetPublicationActionCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>启用已发布快照（同作用域旧 Active 自动归档）。</summary>
    Task<Result<RuleSetPublicationDto>> ActivateAsync(
        RuleSetPublicationActionCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>归档快照。</summary>
    Task<Result<RuleSetPublicationDto>> ArchiveAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>按 Id 查询发布快照元数据。</summary>
    Task<Result<RuleSetPublicationDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>查询规则集发布集合（可按作用域/状态过滤）。</summary>
    Task<Result<IReadOnlyList<RuleSetPublicationDto>>> ListAsync(
        RuleSetScopeType? scopeType = null,
        string? scopeKey = null,
        RuleSetPublicationStatus? status = null,
        CancellationToken cancellationToken = default);
}

/// <summary>测试项-标准绑定应用服务端口。</summary>
public interface ITestItemStandardBindingService
{
    /// <summary>创建绑定。</summary>
    Task<Result<TestItemStandardBindingDto>> CreateAsync(
        CreateTestItemStandardBindingCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新绑定内容。</summary>
    Task<Result<TestItemStandardBindingDto>> UpdateAsync(
        UpdateTestItemStandardBindingCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>变更绑定状态。</summary>
    Task<Result<TestItemStandardBindingDto>> ChangeStatusAsync(
        Guid id,
        ScopeStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>按 Id 查询绑定。</summary>
    Task<Result<TestItemStandardBindingDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>新增或更新绑定额外参数需求（校验参数 Active）。</summary>
    Task<Result<TestItemStandardBindingDto>> SetRequirementAsync(
        SetBindingRequirementCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>移除绑定额外参数需求。</summary>
    Task<Result<TestItemStandardBindingDto>> RemoveRequirementAsync(
        Guid bindingId,
        string paramName,
        CancellationToken cancellationToken = default);

    /// <summary>读取某测试项的绑定集合。</summary>
    Task<Result<IReadOnlyList<TestItemStandardBindingDto>>> ListByTestItemAsync(
        string testItemId,
        CancellationToken cancellationToken = default);
}

/// <summary>需求策略应用服务端口。</summary>
public interface IRequirementPolicyService
{
    /// <summary>创建需求策略。</summary>
    Task<Result<RequirementPolicyDto>> CreateAsync(
        CreateRequirementPolicyCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新需求策略关联规则集与启用状态。</summary>
    Task<Result<RequirementPolicyDto>> UpdateAsync(
        UpdateRequirementPolicyCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>变更需求策略状态。</summary>
    Task<Result<RequirementPolicyDto>> ChangeStatusAsync(
        Guid id,
        ScopeStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>按 Id 查询需求策略。</summary>
    Task<Result<RequirementPolicyDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>读取指定作用域下的需求策略。</summary>
    Task<Result<IReadOnlyList<RequirementPolicyDto>>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default);
}

/// <summary>适用性策略应用服务端口。</summary>
public interface IApplicabilityPolicyService
{
    /// <summary>创建适用性策略（校验 Core 条件 JSON）。</summary>
    Task<Result<ApplicabilityPolicyDto>> CreateAsync(
        CreateApplicabilityPolicyCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新适用性策略（校验 Core 条件 JSON）。</summary>
    Task<Result<ApplicabilityPolicyDto>> UpdateAsync(
        UpdateApplicabilityPolicyCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>变更适用性策略状态。</summary>
    Task<Result<ApplicabilityPolicyDto>> ChangeStatusAsync(
        Guid id,
        ScopeStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>按 Id 查询适用性策略。</summary>
    Task<Result<ApplicabilityPolicyDto>> GetAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>读取指定作用域下的适用性策略。</summary>
    Task<Result<IReadOnlyList<ApplicabilityPolicyDto>>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default);
}

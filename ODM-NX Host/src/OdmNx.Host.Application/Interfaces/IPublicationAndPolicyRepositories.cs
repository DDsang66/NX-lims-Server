using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>规则集发布快照仓储端口。</summary>
public interface IRuleSetPublicationRepository : IRepository<RuleSetPublication, Guid>
{
    /// <summary>按唯一引用字符串读取发布快照。</summary>
    Task<RuleSetPublication?> GetByReferenceAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>读取指定作用域当前 Active 快照；无则返回 null。</summary>
    Task<RuleSetPublication?> GetActiveAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default);

    /// <summary>判断引用字符串是否已存在。</summary>
    Task<bool> ExistsReferenceAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>读取发布快照集合（可按作用域/状态过滤，按作用域与版本排序）。</summary>
    Task<IReadOnlyList<RuleSetPublication>> ListAsync(
        RuleSetScopeType? scopeType = null,
        string? scopeKey = null,
        RuleSetPublicationStatus? status = null,
        CancellationToken cancellationToken = default);
}

/// <summary>测试项-标准绑定仓储端口。</summary>
public interface ITestItemStandardBindingRepository : IRepository<TestItemStandardBinding, Guid>
{
    /// <summary>判断相同测试项与目标标准/标准族的绑定是否已存在。</summary>
    Task<bool> ExistsAsync(
        TestItemId testItemId,
        StandardId? standardId,
        StandardFamilyId? standardFamilyId,
        CancellationToken cancellationToken = default);

    /// <summary>读取某测试项的全部绑定（含额外参数需求与目标标准/标准族）。</summary>
    Task<IReadOnlyList<TestItemStandardBinding>> ListByTestItemAsync(
        TestItemId testItemId,
        CancellationToken cancellationToken = default);

    /// <summary>读取全部绑定（引用反查/配置检查使用，按创建时间排序）。</summary>
    Task<IReadOnlyList<TestItemStandardBinding>> ListAllAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>需求策略仓储端口。</summary>
public interface IRequirementPolicyRepository : IRepository<RequirementPolicy, Guid>
{
    /// <summary>判断同作用域下 PolicyKey 是否已存在。</summary>
    Task<bool> ExistsByKeyAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        string policyKey,
        CancellationToken cancellationToken = default);

    /// <summary>读取指定作用域下全部需求策略（运行时按状态筛选）。</summary>
    Task<IReadOnlyList<RequirementPolicy>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default);

    /// <summary>读取全部需求策略（引用反查/配置检查使用）。</summary>
    Task<IReadOnlyList<RequirementPolicy>> ListAllAsync(
        CancellationToken cancellationToken = default);
}

/// <summary>适用性策略仓储端口。</summary>
public interface IApplicabilityPolicyRepository : IRepository<ApplicabilityPolicy, Guid>
{
    /// <summary>判断同作用域/版本下 PolicyKey 是否已存在。</summary>
    Task<bool> ExistsByKeyVersionAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        string policyKey,
        string version,
        CancellationToken cancellationToken = default);

    /// <summary>读取指定作用域下全部适用性策略（运行时按状态筛选）。</summary>
    Task<IReadOnlyList<ApplicabilityPolicy>> ListByScopeAsync(
        RuleSetScopeType scopeType,
        string? scopeKey,
        CancellationToken cancellationToken = default);

    /// <summary>读取全部适用性策略（引用反查/配置检查使用）。</summary>
    Task<IReadOnlyList<ApplicabilityPolicy>> ListAllAsync(
        CancellationToken cancellationToken = default);
}

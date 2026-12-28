using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 测试项与需求契约应用服务端口。
/// </summary>
public interface ITestItemService
{
    /// <summary>创建测试项（默认 Draft）。</summary>
    Task<Result<TestItemDto>> CreateAsync(
        CreateTestItemCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新测试项基本信息。</summary>
    Task<Result<TestItemDto>> UpdateAsync(
        UpdateTestItemCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>变更测试项状态。</summary>
    Task<Result<TestItemDto>> ChangeStatusAsync(
        string testItemId,
        TestItemStatus status,
        CancellationToken cancellationToken = default);

    /// <summary>查询测试项及其需求组/需求项。</summary>
    Task<Result<TestItemDto>> GetAsync(
        string testItemId,
        CancellationToken cancellationToken = default);

    /// <summary>向测试项添加需求组。</summary>
    Task<Result<TestItemDto>> AddRequirementGroupAsync(
        AddRequirementGroupCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>更新需求组元数据。</summary>
    Task<Result<TestItemDto>> UpdateRequirementGroupAsync(
        UpdateRequirementGroupCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>移除需求组。</summary>
    Task<Result<TestItemDto>> RemoveRequirementGroupAsync(
        string testItemId,
        string groupKey,
        CancellationToken cancellationToken = default);

    /// <summary>新增或更新需求组内的参数需求（校验引用的 ParamDefinition 存在且 Active）。</summary>
    Task<Result<TestItemDto>> SetRequirementAsync(
        SetTestItemRequirementCommand command,
        CancellationToken cancellationToken = default);

    /// <summary>移除需求组内的参数需求。</summary>
    Task<Result<TestItemDto>> RemoveRequirementAsync(
        string testItemId,
        string groupKey,
        string paramName,
        CancellationToken cancellationToken = default);

    /// <summary>查询全部测试项及需求。</summary>
    Task<Result<IReadOnlyList<TestItemDto>>> ListAsync(
        CancellationToken cancellationToken = default);
}

using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class TestItemServiceTests
{
    /// <summary>验证测试项创建/更新/状态/需求组需求全链路及引用参数校验。</summary>
    [Fact]
    public async Task TestItemLifecycle_AndRequirements_Work()
    {
        var testItems = new InMemoryTestItemRepository();
        var paramsRepo = new InMemoryParamDefinitionRepository();
        var service = new TestItemService(testItems, paramsRepo, new FakeUnitOfWork());

        // 准备活跃参数定义
        var activeParam = ParamDefinition.Create(
            ParamDefinitionId.Create("FiberType"),
            ParamValueType.String,
            displayName: "Fiber Type");
        activeParam.Activate();
        await paramsRepo.AddAsync(activeParam);

        var inactiveParam = ParamDefinition.Create(
            ParamDefinitionId.Create("InactiveParam"),
            ParamValueType.String);
        await paramsRepo.AddAsync(inactiveParam);

        var created = await service.CreateAsync(new CreateTestItemCommand(
            "DIM_001",
            "Dimensional Stability",
            "尺寸稳定性",
            "desc",
            TestGroup.Physics));
        Assert.True(created.IsSuccess);
        Assert.Equal("DIM_001", created.Value!.TestItemId);
        Assert.Equal(TestItemStatus.Draft, created.Value.Status);

        var duplicate = await service.CreateAsync(new CreateTestItemCommand(
            "dim_001", "X", "Y", null, TestGroup.Physics));
        Assert.True(duplicate.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicate.Error!.Code);

        var updated = await service.UpdateAsync(new UpdateTestItemCommand(
            "DIM_001", "New En", "新中文", null, TestGroup.Wet, false));
        Assert.True(updated.IsSuccess);
        Assert.Equal("New En", updated.Value!.NameEn);
        Assert.Equal(TestGroup.Wet, updated.Value.Group);

        var status = await service.ChangeStatusAsync("DIM_001", TestItemStatus.Active);
        Assert.True(status.IsSuccess);
        Assert.Equal(TestItemStatus.Active, status.Value!.Status);

        var groupResult = await service.AddRequirementGroupAsync(new AddRequirementGroupCommand(
            "DIM_001", "PreWash", "预洗需求", RequirementGroupRole.Preparation, "{\"$type\":\"and\"}"));
        Assert.True(groupResult.IsSuccess);
        Assert.Single(groupResult.Value!.RequirementGroups);

        var missingParam = await service.SetRequirementAsync(new SetTestItemRequirementCommand(
            "DIM_001", "PreWash", "NotExist", true, RequirementMissingPolicy.RequireInput));
        Assert.True(missingParam.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingParam.Error!.Code);

        var inactiveParamResult = await service.SetRequirementAsync(new SetTestItemRequirementCommand(
            "DIM_001", "PreWash", "InactiveParam", true, RequirementMissingPolicy.RequireInput));
        Assert.True(inactiveParamResult.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, inactiveParamResult.Error!.Code);

        var requirement = await service.SetRequirementAsync(new SetTestItemRequirementCommand(
            "DIM_001", "PreWash", "FiberType", false, RequirementMissingPolicy.UseDefault, "Cotton", "ISO"));
        Assert.True(requirement.IsSuccess);
        var groupDto = Assert.Single(requirement.Value!.RequirementGroups);
        var requirementDto = Assert.Single(groupDto.Requirements);
        Assert.Equal("FiberType", requirementDto.ParamName);
        Assert.Equal("Cotton", requirementDto.DefaultValue);
        Assert.Equal("ISO", requirementDto.SourcePreference);

        var upserted = await service.SetRequirementAsync(new SetTestItemRequirementCommand(
            "DIM_001", "PreWash", "fibertype", true, RequirementMissingPolicy.RequireInput));
        Assert.True(upserted.IsSuccess);
        Assert.Single(Assert.Single(upserted.Value!.RequirementGroups).Requirements);

        var fetched = await service.GetAsync("dim_001");
        Assert.True(fetched.IsSuccess);
        Assert.Equal(RequirementGroupRole.Preparation, fetched.Value!.RequirementGroups[0].Role);

        var removedRequirement = await service.RemoveRequirementAsync("DIM_001", "PreWash", "FiberType");
        Assert.True(removedRequirement.IsSuccess);
        Assert.Empty(removedRequirement.Value!.RequirementGroups[0].Requirements);

        var removedGroup = await service.RemoveRequirementGroupAsync("DIM_001", "PreWash");
        Assert.True(removedGroup.IsSuccess);
        Assert.Empty(removedGroup.Value!.RequirementGroups);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
            => action(cancellationToken);

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default)
            => await action(cancellationToken);
    }

    private sealed class InMemoryTestItemRepository : ITestItemRepository
    {
        private readonly Dictionary<string, TestItem> _items = new(StringComparer.OrdinalIgnoreCase);

        public ValueTask<TestItem?> GetByIdAsync(TestItemId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id.Value, out var item) ? item : null);

        public ValueTask AddAsync(TestItem entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id.Value] = entity;
            return ValueTask.CompletedTask;
        }

        public void Update(TestItem entity) => _items[entity.Id.Value] = entity;

        public void Remove(TestItem entity) => _items.Remove(entity.Id.Value);

        public Task<bool> ExistsAsync(TestItemId id, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(id.Value));
    
        public Task<IReadOnlyList<TestItem>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TestItem>>(_items.Values.ToArray());
}

    private sealed class InMemoryParamDefinitionRepository : IParamDefinitionRepository
    {
        private readonly Dictionary<string, ParamDefinition> _items = new(StringComparer.OrdinalIgnoreCase);

        public ValueTask<ParamDefinition?> GetByIdAsync(ParamDefinitionId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id.Value, out var item) ? item : null);

        public ValueTask AddAsync(ParamDefinition entity, CancellationToken cancellationToken = default)
        {
            _items[entity.ParamName] = entity;
            return ValueTask.CompletedTask;
        }

        public void Update(ParamDefinition entity) => _items[entity.ParamName] = entity;

        public void Remove(ParamDefinition entity) => _items.Remove(entity.ParamName);

        public Task<ParamDefinition?> GetByNameAsync(string paramName, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.TryGetValue(paramName.Trim(), out var item) ? item : null);

        public Task<bool> ExistsByNameAsync(string paramName, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(paramName.Trim()));
    
        public Task<IReadOnlyList<ParamDefinition>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ParamDefinition>>(_items.Values.ToArray());
}
}

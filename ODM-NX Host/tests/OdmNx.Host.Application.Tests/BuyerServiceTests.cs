using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class BuyerServiceTests
{
    /// <summary>验证买家、套餐、套餐行、策略全链路及目标引用校验。</summary>
    [Fact]
    public async Task BuyerService_ManagesPackagesLinesAndPolicies()
    {
        var buyers = new InMemoryBuyerRepository();
        var paramsRepo = new InMemoryParamDefinitionRepository();
        var testItems = new InMemoryTestItemRepository();
        var families = new InMemoryStandardFamilyRepository();
        var standards = new InMemoryStandardRepository();
        var service = new BuyerService(buyers, paramsRepo, testItems, standards, families, new FakeUnitOfWork());

        var activeParam = ParamDefinition.Create(ParamDefinitionId.Create("WashCycles"), ParamValueType.Number);
        activeParam.Activate();
        await paramsRepo.AddAsync(activeParam);
        await testItems.AddAsync(TestItem.Create(TestItemId.Create("DIM_001"), "DIM", "尺寸", null, TestGroup.Physics));
        await families.AddAsync(StandardFamily.Create(StandardFamilyId.Create("ISO-FAM"), "Family"));
        await standards.AddAsync(Standard.Create(StandardId.Create("ISO-12945-2"), "Pilling"));

        var created = await service.CreateAsync(new CreateBuyerCommand("Mango", "Mango Buyer"));
        Assert.True(created.IsSuccess);
        Assert.Equal("Mango", created.Value!.BuyerId);
        Assert.Equal(PackageSelectionPolicyMode.ConflictError, created.Value.DefaultPackageSelectionPolicy);

        var duplicate = await service.CreateAsync(new CreateBuyerCommand("mango", "Dup"));
        Assert.True(duplicate.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicate.Error!.Code);

        var updated = await service.UpdateAsync(new UpdateBuyerCommand(
            "Mango", "Mango 2", null, PackageSelectionPolicyMode.Priority));
        Assert.True(updated.IsSuccess);
        Assert.Equal(PackageSelectionPolicyMode.Priority, updated.Value!.DefaultPackageSelectionPolicy);

        var package = await service.AddPackageAsync(new AddBuyerPackageCommand("Mango", "PKG-A", "A套餐", "A", "1.0"));
        Assert.True(package.IsSuccess);
        Assert.Single(package.Value!.Packages);

        var missingTarget = await service.AddPackageLineAsync(new AddPackageLineCommand(
            "Mango", "PKG-A", "L-1", TestItemId: "NO-TEST"));
        Assert.True(missingTarget.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingTarget.Error!.Code);

        var noTarget = await service.AddPackageLineAsync(new AddPackageLineCommand("Mango", "PKG-A", "L-1"));
        Assert.True(noTarget.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, noTarget.Error!.Code);

        var line = await service.AddPackageLineAsync(new AddPackageLineCommand(
            "Mango", "PKG-A", "L-1", TestItemId: "DIM_001", StandardFamilyId: "ISO-FAM", StandardId: "ISO-12945-2",
            RuleSetRef: "manual-ref", Priority: 10, IsDefault: true));
        Assert.True(line.IsSuccess);
        var lineDto = Assert.Single(line.Value!.Packages[0].Lines);
        Assert.Equal("DIM_001", lineDto.TestItemId);
        Assert.Equal("ISO-FAM", lineDto.StandardFamilyId);
        Assert.Equal("ISO-12945-2", lineDto.StandardId);

        var updatedLine = await service.UpdatePackageLineAsync(new UpdatePackageLineCommand(
            "Mango", "PKG-A", "L-1", "DIM_001", null, null, "manual-ref2", null, false, null));
        Assert.True(updatedLine.IsSuccess);
        Assert.Null(updatedLine.Value!.Packages[0].Lines[0].StandardId);

        var missingParamPolicy = await service.AddManualPolicyAsync(new AddBuyerManualPolicyCommand(
            "Mango", "P1", BuyerManualPolicyType.OverrideRuleSet, "ref", TargetParameters: new[] { "NotExist" }));
        Assert.True(missingParamPolicy.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingParamPolicy.Error!.Code);

        var policy = await service.AddManualPolicyAsync(new AddBuyerManualPolicyCommand(
            "Mango", "P1", BuyerManualPolicyType.OverrideRuleSet, "ref",
            TargetScope: "DIM_001", TargetParameters: new[] { "WashCycles" }));
        Assert.True(policy.IsSuccess);
        Assert.Single(policy.Value!.ManualPolicies);

        var updatedPolicy = await service.UpdateManualPolicyAsync(new UpdateBuyerManualPolicyCommand(
            "Mango", "P1", BuyerManualPolicyType.ApplicabilityPolicy, "ref2", null, null, false));
        Assert.True(updatedPolicy.IsSuccess);
        Assert.Equal(BuyerManualPolicyType.ApplicabilityPolicy, updatedPolicy.Value!.ManualPolicies[0].PolicyType);

        var status = await service.ChangeStatusAsync("Mango", ScopeStatus.Active);
        Assert.True(status.IsSuccess);
        Assert.Equal(ScopeStatus.Active, status.Value!.Status);

        var removedLine = await service.RemovePackageLineAsync("Mango", "PKG-A", "L-1");
        Assert.True(removedLine.IsSuccess);
        Assert.Empty(removedLine.Value!.Packages[0].Lines);

        var removedPolicy = await service.RemoveManualPolicyAsync("Mango", "P1");
        Assert.True(removedPolicy.IsSuccess);
        Assert.Empty(removedPolicy.Value!.ManualPolicies);

        var removedPackage = await service.RemovePackageAsync("Mango", "PKG-A");
        Assert.True(removedPackage.IsSuccess);
        Assert.Empty(removedPackage.Value!.Packages);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
            => action(cancellationToken);
        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
            => await action(cancellationToken);
    }

    private sealed class InMemoryBuyerRepository : IBuyerRepository
    {
        private readonly Dictionary<string, Buyer> _items = new(StringComparer.OrdinalIgnoreCase);
        public ValueTask<Buyer?> GetByIdAsync(BuyerId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id.Value, out var item) ? item : null);
        public ValueTask AddAsync(Buyer entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id.Value] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(Buyer entity) => _items[entity.Id.Value] = entity;
        public void Remove(Buyer entity) => _items.Remove(entity.Id.Value);
        public Task<bool> ExistsAsync(BuyerId id, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(id.Value));
    
        public Task<IReadOnlyList<Buyer>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Buyer>>(_items.Values.ToArray());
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

    private sealed class InMemoryStandardRepository : IStandardRepository
    {
        private readonly Dictionary<string, Standard> _items = new(StringComparer.OrdinalIgnoreCase);
        public ValueTask<Standard?> GetByIdAsync(StandardId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id.Value, out var item) ? item : null);
        public ValueTask AddAsync(Standard entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id.Value] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(Standard entity) => _items[entity.Id.Value] = entity;
        public void Remove(Standard entity) => _items.Remove(entity.Id.Value);
        public Task<bool> ExistsAsync(StandardId id, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(id.Value));
    
        public Task<IReadOnlyList<Standard>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<Standard>>(_items.Values.ToArray());
}

    private sealed class InMemoryStandardFamilyRepository : IStandardFamilyRepository
    {
        private readonly Dictionary<string, StandardFamily> _items = new(StringComparer.OrdinalIgnoreCase);
        public ValueTask<StandardFamily?> GetByIdAsync(StandardFamilyId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id.Value, out var item) ? item : null);
        public ValueTask AddAsync(StandardFamily entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id.Value] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(StandardFamily entity) => _items[entity.Id.Value] = entity;
        public void Remove(StandardFamily entity) => _items.Remove(entity.Id.Value);
        public Task<bool> ExistsAsync(StandardFamilyId id, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(id.Value));
    
        public Task<IReadOnlyList<StandardFamily>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<StandardFamily>>(_items.Values.ToArray());
}
}

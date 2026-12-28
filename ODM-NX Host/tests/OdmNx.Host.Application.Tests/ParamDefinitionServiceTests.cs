using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class ParamDefinitionServiceTests
{
    /// <summary>验证创建、重复检测、更新、启用、废弃、查询的完整用例链路。</summary>
    [Fact]
    public async Task CreateUpdateActivateDeprecateAndGet_Work()
    {
        var repository = new InMemoryParamDefinitionRepository();
        var service = new ParamDefinitionService(repository, new FakeUnitOfWork());

        var created = await service.CreateAsync(new CreateParamDefinitionCommand(
            "FiberType",
            ParamValueType.String,
            DisplayName: "Fiber Type",
            AllowedValues: new object?[] { "Cotton", "Wool" }));

        Assert.True(created.IsSuccess);
        Assert.Equal("FiberType", created.Value!.ParamName);
        Assert.Equal(ParamDefinitionStatus.Draft, created.Value.Status);
        Assert.Equal(new object?[] { "Cotton", "Wool" }, created.Value.AllowedValues);

        var duplicate = await service.CreateAsync(new CreateParamDefinitionCommand(
            "fibertype",
            ParamValueType.String));
        Assert.True(duplicate.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicate.Error!.Code);

        var updated = await service.UpdateAsync("FiberType", new UpdateParamDefinitionCommand(
            ParamValueType.String,
            DisplayName: "Fiber Type Updated",
            Unit: "code",
            AllowedValues: new object?[] { "Cotton" }));
        Assert.True(updated.IsSuccess);
        Assert.Equal("Fiber Type Updated", updated.Value!.DisplayName);
        Assert.Equal("code", updated.Value.Unit);

        var activated = await service.ActivateAsync("fibertype");
        Assert.True(activated.IsSuccess);
        Assert.Equal(ParamDefinitionStatus.Active, activated.Value!.Status);

        var fetched = await service.GetAsync("FIBERTYPE");
        Assert.True(fetched.IsSuccess);
        Assert.Equal(ParamDefinitionStatus.Active, fetched.Value!.Status);

        var deprecated = await service.DeprecateAsync("FiberType");
        Assert.True(deprecated.IsSuccess);
        Assert.Equal(ParamDefinitionStatus.Deprecated, deprecated.Value!.Status);

        var updateDeprecated = await service.UpdateAsync("FiberType", new UpdateParamDefinitionCommand(ParamValueType.String));
        Assert.True(updateDeprecated.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, updateDeprecated.Error!.Code);

        var activateDeprecated = await service.ActivateAsync("FiberType");
        Assert.True(activateDeprecated.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, activateDeprecated.Error!.Code);
    }

    /// <summary>验证参数名非法与找不到记录时的错误码。</summary>
    [Fact]
    public async Task InvalidNameAndNotFound_ReturnExpectedErrors()
    {
        var service = new ParamDefinitionService(new InMemoryParamDefinitionRepository(), new FakeUnitOfWork());

        var invalid = await service.CreateAsync(new CreateParamDefinitionCommand(" ", ParamValueType.String));
        Assert.True(invalid.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, invalid.Error!.Code);

        var missing = await service.GetAsync("NotExist");
        Assert.True(missing.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missing.Error!.Code);
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(1);

        public Task<T> ExecuteInTransactionAsync<T>(
            Func<CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default)
            => action(cancellationToken);

        public async Task ExecuteInTransactionAsync(
            Func<CancellationToken, Task> action,
            CancellationToken cancellationToken = default)
            => await action(cancellationToken);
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

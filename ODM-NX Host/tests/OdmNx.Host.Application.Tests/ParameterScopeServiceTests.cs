using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class ParameterScopeServiceTests
{
    /// <summary>验证标准族、标准、设备配置的创建、贡献声明、参数引用校验与状态流转。</summary>
    [Fact]
    public async Task ScopeServices_CreateAndManageContributions()
    {
        var paramsRepo = new InMemoryParamDefinitionRepository();
        var families = new InMemoryStandardFamilyRepository();
        var standards = new InMemoryStandardRepository();
        var profiles = new InMemoryProcedureProfileRepository();
        var uow = new FakeUnitOfWork();

        var activeParam = ParamDefinition.Create(ParamDefinitionId.Create("PillingGrade"), ParamValueType.Number);
        activeParam.Activate();
        await paramsRepo.AddAsync(activeParam);

        var familyService = new StandardFamilyService(families, paramsRepo, uow);
        var standardService = new StandardService(standards, families, paramsRepo, uow);
        var profileService = new ProcedureProfileService(profiles, paramsRepo, uow);

        var familyResult = await familyService.CreateAsync(new CreateStandardFamilyCommand(
            "ISO-12945", "Pilling Family", ProvidedCapabilities: new[] { "PillingTest" }));
        Assert.True(familyResult.IsSuccess);
        Assert.Equal("ISO-12945", familyResult.Value!.Code);

        var missingFamilyStandard = await standardService.CreateAsync(new CreateStandardCommand(
            "ISO-12945-2", "Pilling 2", FamilyId: "NO-FAMILY"));
        Assert.True(missingFamilyStandard.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingFamilyStandard.Error!.Code);

        var standardResult = await standardService.CreateAsync(new CreateStandardCommand(
            "ISO-12945-2", "Pilling 2", FamilyId: "ISO-12945", ProvidedCapabilities: new[] { "PillingTest" }));
        Assert.True(standardResult.IsSuccess);
        Assert.Equal("ISO-12945", standardResult.Value!.FamilyId);

        var missingParam = await standardService.SetContributionAsync(new SetStandardContributionCommand(
            "ISO-12945-2", "NotExist"));
        Assert.True(missingParam.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingParam.Error!.Code);

        var contribution = await standardService.SetContributionAsync(new SetStandardContributionCommand(
            "ISO-12945-2", "PillingGrade", true, 10, new[] { "FabricStructure" }));
        Assert.True(contribution.IsSuccess);
        var dto = Assert.Single(contribution.Value!.ProvidedParameters);
        Assert.Equal("PillingGrade", dto.ParamName);
        Assert.True(dto.IsDefaultProducer);
        Assert.Equal("FabricStructure", Assert.Single(dto.RequiredInputs));

        var familyContribution = await familyService.SetContributionAsync(new SetStandardFamilyContributionCommand(
            "ISO-12945", "PillingGrade", Priority: 5));
        Assert.True(familyContribution.IsSuccess);
        Assert.Single(familyContribution.Value!.ProvidedParameters);

        var profileResult = await profileService.CreateAsync(new CreateProcedureProfileCommand(
            "Miele-W1", "Miele W1", ProvidedCapabilities: new[] { "PreWashProcedure" }));
        Assert.True(profileResult.IsSuccess);
        Assert.Equal("Miele W1", profileResult.Value!.Name);

        var profileContribution = await profileService.SetContributionAsync(new SetProcedureProfileContributionCommand(
            "Miele-W1", "PillingGrade", RequiredInputs: new[] { "MachineModel" }));
        Assert.True(profileContribution.IsSuccess);
        Assert.Single(profileContribution.Value!.ProvidedParameters);

        var status = await standardService.ChangeStatusAsync("ISO-12945-2", ScopeStatus.Active);
        Assert.True(status.IsSuccess);
        Assert.Equal(ScopeStatus.Active, status.Value!.Status);

        var removed = await standardService.RemoveContributionAsync("ISO-12945-2", "pillinggrade");
        Assert.True(removed.IsSuccess);
        Assert.Empty(removed.Value!.ProvidedParameters);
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

    private sealed class InMemoryProcedureProfileRepository : IProcedureProfileRepository
    {
        private readonly Dictionary<string, ProcedureProfile> _items = new(StringComparer.OrdinalIgnoreCase);
        public ValueTask<ProcedureProfile?> GetByIdAsync(ProcedureProfileId id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id.Value, out var item) ? item : null);
        public ValueTask AddAsync(ProcedureProfile entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id.Value] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(ProcedureProfile entity) => _items[entity.Id.Value] = entity;
        public void Remove(ProcedureProfile entity) => _items.Remove(entity.Id.Value);
        public Task<bool> ExistsAsync(ProcedureProfileId id, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.ContainsKey(id.Value));
    
        public Task<IReadOnlyList<ProcedureProfile>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ProcedureProfile>>(_items.Values.ToArray());
}
}

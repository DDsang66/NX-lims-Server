using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Aggregates.Bindings;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.Policies;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class PublicationAndPolicyServiceTests
{
    private const string ValidCondition =
        "{\"$type\":\"comparison\",\"left\":{\"$type\":\"field\",\"path\":\"Mode\"},\"operator\":\"Equal\",\"right\":{\"$type\":\"literal\",\"value\":\"NA\"}}";

    /// <summary>验证规则集发布草稿校验、内容更新、发布/启用归档旧 Active 与归档。</summary>
    [Fact]
    public async Task RuleSetPublicationService_ManagesLifecycleAndValidation()
    {
        var repository = new InMemoryPublicationRepository();
        var clock = new MutableClock(new DateTime(2026, 12, 24, 8, 0, 0, DateTimeKind.Utc));
        var service = new RuleSetPublicationService(repository, clock, new FakeUnitOfWork());

        var invalidJson = await service.CreateAsync(new CreateRuleSetPublicationCommand(
            RuleSetScopeType.Global, null, "1.0.0", "1.0", "{not-json"));
        Assert.True(invalidJson.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, invalidJson.Error!.Code);

        var versionMismatch = await service.CreateAsync(new CreateRuleSetPublicationCommand(
            RuleSetScopeType.Global, null, "1.0.0", "1.0", BuildRuleSetJson("9.9.9")));
        Assert.True(versionMismatch.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, versionMismatch.Error!.Code);
        Assert.Contains(versionMismatch.Error.Details!, item => item.Contains("does not match publication version"));

        var created = await service.CreateAsync(new CreateRuleSetPublicationCommand(
            RuleSetScopeType.Global, "ignored", "1.0.0", "1.0", BuildRuleSetJson("1.0.0")));
        Assert.True(created.IsSuccess);
        Assert.Equal("Global@1.0.0", created.Value!.Reference);
        Assert.Equal(string.Empty, created.Value.ScopeKey);
        Assert.Equal(RuleSetPublicationStatus.Draft, created.Value.Status);

        var duplicate = await service.CreateAsync(new CreateRuleSetPublicationCommand(
            RuleSetScopeType.Global, null, "1.0.0", "1.0", BuildRuleSetJson("1.0.0")));
        Assert.True(duplicate.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicate.Error!.Code);

        var updated = await service.UpdateContentAsync(new UpdateRuleSetPublicationContentCommand(
            created.Value.Id,
            BuildRuleSetJson("1.0.0", "Z")));
        Assert.True(updated.IsSuccess);
        Assert.NotEqual(created.Value.ContentHash, updated.Value!.ContentHash);

        var missing = await service.GetAsync(Guid.NewGuid());
        Assert.True(missing.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missing.Error!.Code);

        var publishMissing = await service.PublishAsync(new RuleSetPublicationActionCommand(Guid.NewGuid(), "alice"));
        Assert.True(publishMissing.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, publishMissing.Error!.Code);

        var published = await service.PublishAsync(new RuleSetPublicationActionCommand(created.Value.Id, "alice"));
        Assert.True(published.IsSuccess);
        Assert.Equal(RuleSetPublicationStatus.Published, published.Value!.Status);
        Assert.Equal(clock.UtcNow, published.Value.PublishedAtUtc);
        Assert.Equal("alice", published.Value.PublishedBy);

        var updatePublished = await service.UpdateContentAsync(new UpdateRuleSetPublicationContentCommand(
            created.Value.Id,
            BuildRuleSetJson("1.0.0", "W")));
        Assert.True(updatePublished.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, updatePublished.Error!.Code);

        var activated = await service.ActivateAsync(new RuleSetPublicationActionCommand(created.Value.Id, "bob"));
        Assert.True(activated.IsSuccess);
        Assert.Equal(RuleSetPublicationStatus.Active, activated.Value!.Status);

        var second = await service.CreateAsync(new CreateRuleSetPublicationCommand(
            RuleSetScopeType.Global, null, "2.0.0", "1.0", BuildRuleSetJson("2.0.0")));
        Assert.True(second.IsSuccess);
        var publishSecond = await service.PublishAsync(new RuleSetPublicationActionCommand(second.Value!.Id));
        Assert.True(publishSecond.IsSuccess);
        var activateSecond = await service.ActivateAsync(new RuleSetPublicationActionCommand(second.Value.Id, "bob"));
        Assert.True(activateSecond.IsSuccess);
        Assert.Equal(RuleSetPublicationStatus.Active, activateSecond.Value!.Status);

        var firstAfter = await service.GetAsync(created.Value.Id);
        Assert.True(firstAfter.IsSuccess);
        Assert.Equal(RuleSetPublicationStatus.Archived, firstAfter.Value!.Status);

        var archived = await service.ArchiveAsync(second.Value.Id);
        Assert.True(archived.IsSuccess);
        Assert.Equal(RuleSetPublicationStatus.Archived, archived.Value!.Status);
    }

    /// <summary>验证绑定服务的目标引用、重复保护、额外需求参数校验与更新。</summary>
    [Fact]
    public async Task BindingService_ManagesBindingsAndRequirements()
    {
        var bindings = new InMemoryBindingRepository();
        var testItems = new InMemoryTestItemRepository();
        var standards = new InMemoryStandardRepository();
        var families = new InMemoryStandardFamilyRepository();
        var parameters = new InMemoryParamDefinitionRepository();
        var service = new TestItemStandardBindingService(
            bindings, testItems, standards, families, parameters, new FakeUnitOfWork());

        await testItems.AddAsync(TestItem.Create(TestItemId.Create("DIM_001"), "DIM", "尺寸", null, TestGroup.Physics));
        await standards.AddAsync(Standard.Create(StandardId.Create("ISO-12945-2"), "Pilling"));
        await families.AddAsync(StandardFamily.Create(StandardFamilyId.Create("ISO-12945"), "Pilling Family"));
        var activeParam = ParamDefinition.Create(ParamDefinitionId.Create("WashCycles"), ParamValueType.Number);
        activeParam.Activate();
        await parameters.AddAsync(activeParam);
        await parameters.AddAsync(ParamDefinition.Create(ParamDefinitionId.Create("DraftParam"), ParamValueType.String));

        var missingItem = await service.CreateAsync(new CreateTestItemStandardBindingCommand(
            "NO-ITEM", "ISO-12945-2", null));
        Assert.True(missingItem.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingItem.Error!.Code);

        var invalidTargets = await service.CreateAsync(new CreateTestItemStandardBindingCommand(
            "DIM_001", "ISO-12945-2", "ISO-12945"));
        Assert.True(invalidTargets.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, invalidTargets.Error!.Code);

        var created = await service.CreateAsync(new CreateTestItemStandardBindingCommand(
            "DIM_001", "ISO-12945-2", null, "ref", "pref", 10));
        Assert.True(created.IsSuccess);
        Assert.Equal("DIM_001", created.Value!.TestItemId);
        Assert.Equal("ISO-12945-2", created.Value.StandardId);
        Assert.Null(created.Value.StandardFamilyId);

        var duplicate = await service.CreateAsync(new CreateTestItemStandardBindingCommand(
            "DIM_001", "ISO-12945-2", null));
        Assert.True(duplicate.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicate.Error!.Code);

        var familyBinding = await service.CreateAsync(new CreateTestItemStandardBindingCommand(
            "DIM_001", null, "ISO-12945"));
        Assert.True(familyBinding.IsSuccess);

        var unknownParam = await service.SetRequirementAsync(new SetBindingRequirementCommand(
            created.Value.Id,
            "Unknown",
            false,
            RequirementMissingPolicy.RequireInput));
        Assert.True(unknownParam.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, unknownParam.Error!.Code);

        var draftParam = await service.SetRequirementAsync(new SetBindingRequirementCommand(
            created.Value.Id,
            "DraftParam",
            false,
            RequirementMissingPolicy.RequireInput));
        Assert.True(draftParam.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, draftParam.Error!.Code);

        var invalidDefault = await service.SetRequirementAsync(new SetBindingRequirementCommand(
            created.Value.Id,
            "WashCycles",
            false,
            RequirementMissingPolicy.UseDefault));
        Assert.True(invalidDefault.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, invalidDefault.Error!.Code);

        var setRequirement = await service.SetRequirementAsync(new SetBindingRequirementCommand(
            created.Value.Id,
            "WashCycles",
            false,
            RequirementMissingPolicy.UseDefault,
            DefaultValue: 3,
            SourcePreference: "ISO-12945-2"));
        Assert.True(setRequirement.IsSuccess);
        var requirementDto = Assert.Single(setRequirement.Value!.ExtraParameterRequirements);
        Assert.Equal("WashCycles", requirementDto.ParamName);
        Assert.Equal(3, requirementDto.DefaultValue);
        Assert.Equal("ISO-12945-2", requirementDto.SourcePreference);

        var updated = await service.UpdateAsync(new UpdateTestItemStandardBindingCommand(
            created.Value.Id, null, "ISO-12945", null, null, null, ScopeStatus.Active, null));
        Assert.True(updated.IsSuccess);
        Assert.Null(updated.Value!.StandardId);
        Assert.Equal("ISO-12945", updated.Value.StandardFamilyId);
        Assert.Equal(ScopeStatus.Active, updated.Value.Status);

        var status = await service.ChangeStatusAsync(created.Value.Id, ScopeStatus.Draft);
        Assert.True(status.IsSuccess);

        var removed = await service.RemoveRequirementAsync(created.Value.Id, "WashCycles");
        Assert.True(removed.IsSuccess);
        Assert.Empty(removed.Value!.ExtraParameterRequirements);

        var removeAgain = await service.RemoveRequirementAsync(created.Value.Id, "WashCycles");
        Assert.True(removeAgain.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, removeAgain.Error!.Code);
    }

    /// <summary>验证需求策略与适用性策略服务对关联发布、条件 JSON 校验与状态的约束。</summary>
    [Fact]
    public async Task PolicyServices_ValidatePublicationsAndConditions()
    {
        var publications = new InMemoryPublicationRepository();
        var requirementPolicies = new InMemoryRequirementPolicyRepository();
        var applicabilityPolicies = new InMemoryApplicabilityPolicyRepository();
        var unitOfWork = new FakeUnitOfWork();

        var publication = RuleSetPublication.Create(
            RuleSetScopeType.TestItem,
            "DIM_001",
            "1.0.0",
            "1.0",
            BuildRuleSetJson("1.0.0"));
        await publications.AddAsync(publication);

        var requirementService = new RequirementPolicyService(requirementPolicies, publications, unitOfWork);
        var draftPublication = await requirementService.CreateAsync(new CreateRequirementPolicyCommand(
            "PreWash", RuleSetScopeType.TestItem, "DIM_001", publication.Id));
        Assert.True(draftPublication.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, draftPublication.Error!.Code);

        publication.Publish(DateTime.UtcNow, "alice");
        var created = await requirementService.CreateAsync(new CreateRequirementPolicyCommand(
            "PreWash", RuleSetScopeType.TestItem, "DIM_001", publication.Id));
        Assert.True(created.IsSuccess);
        Assert.Equal(RuleSetScopeType.TestItem, created.Value!.ScopeType);
        Assert.Equal(ScopeStatus.Draft, created.Value.Status);

        var duplicate = await requirementService.CreateAsync(new CreateRequirementPolicyCommand(
            "prewash", RuleSetScopeType.TestItem, "DIM_001", publication.Id));
        Assert.True(duplicate.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicate.Error!.Code);

        var missingPublication = await requirementService.UpdateAsync(new UpdateRequirementPolicyCommand(
            created.Value.Id, Guid.NewGuid(), false));
        Assert.True(missingPublication.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, missingPublication.Error!.Code);

        var updated = await requirementService.UpdateAsync(new UpdateRequirementPolicyCommand(
            created.Value.Id, publication.Id, false));
        Assert.True(updated.IsSuccess);
        Assert.False(updated.Value!.IsEnabled);

        var status = await requirementService.ChangeStatusAsync(created.Value.Id, ScopeStatus.Active);
        Assert.True(status.IsSuccess);
        Assert.Equal(ScopeStatus.Active, status.Value!.Status);

        var applicabilityService = new ApplicabilityPolicyService(applicabilityPolicies, unitOfWork);
        var invalidCondition = await applicabilityService.CreateAsync(new CreateApplicabilityPolicyCommand(
            "NA", RuleSetScopeType.Standard, "ISO-12945-2", ApplicabilityTargetType.RequirementGroup, "Base",
            "{not-json", ApplicabilityOutcome.NotApplicable, "NOT_APPLICABLE"));
        Assert.True(invalidCondition.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, invalidCondition.Error!.Code);

        var structurallyInvalid = await applicabilityService.CreateAsync(new CreateApplicabilityPolicyCommand(
            "NA", RuleSetScopeType.Standard, "ISO-12945-2", ApplicabilityTargetType.RequirementGroup, "Base",
            "{\"$type\":\"comparison\",\"left\":{\"$type\":\"field\",\"path\":\"A\"}}",
            ApplicabilityOutcome.NotApplicable,
            "NOT_APPLICABLE"));
        Assert.True(structurallyInvalid.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, structurallyInvalid.Error!.Code);

        var createdApplicability = await applicabilityService.CreateAsync(new CreateApplicabilityPolicyCommand(
            "NA", RuleSetScopeType.Standard, "ISO-12945-2", ApplicabilityTargetType.RequirementGroup, "Base",
            ValidCondition, ApplicabilityOutcome.NotApplicable, "NOT_APPLICABLE", "Not applicable"));
        Assert.True(createdApplicability.IsSuccess);
        Assert.Equal("1.0", createdApplicability.Value!.Version);

        var duplicateApplicability = await applicabilityService.CreateAsync(new CreateApplicabilityPolicyCommand(
            "na", RuleSetScopeType.Standard, "ISO-12945-2", ApplicabilityTargetType.RequirementGroup, "Base",
            ValidCondition, ApplicabilityOutcome.NotApplicable, "NOT_APPLICABLE"));
        Assert.True(duplicateApplicability.IsFailure);
        Assert.Equal(HostErrorCodes.AlreadyExists, duplicateApplicability.Error!.Code);

        var otherVersion = await applicabilityService.CreateAsync(new CreateApplicabilityPolicyCommand(
            "NA", RuleSetScopeType.Standard, "ISO-12945-2", ApplicabilityTargetType.RequirementGroup, "Base",
            ValidCondition, ApplicabilityOutcome.NotApplicable, "NOT_APPLICABLE", Version: "2.0"));
        Assert.True(otherVersion.IsSuccess);
        Assert.Equal("2.0", otherVersion.Value!.Version);

        var updateInvalid = await applicabilityService.UpdateAsync(new UpdateApplicabilityPolicyCommand(
            createdApplicability.Value.Id, ApplicabilityTargetType.RequirementGroup, "Base",
            " ", ApplicabilityOutcome.NotApplicable, "NOT_APPLICABLE", null));
        Assert.True(updateInvalid.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, updateInvalid.Error!.Code);

        var updatedApplicability = await applicabilityService.UpdateAsync(new UpdateApplicabilityPolicyCommand(
            createdApplicability.Value.Id, ApplicabilityTargetType.Parameter, "WashCycles",
            ValidCondition, ApplicabilityOutcome.Applicable, "APPLICABLE", "Applicable"));
        Assert.True(updatedApplicability.IsSuccess);
        Assert.Equal(ApplicabilityTargetType.Parameter, updatedApplicability.Value!.TargetType);
        Assert.Equal("APPLICABLE", updatedApplicability.Value.ReasonCode);

        var applicabilityStatus = await applicabilityService.ChangeStatusAsync(
            createdApplicability.Value.Id, ScopeStatus.Active);
        Assert.True(applicabilityStatus.IsSuccess);
        Assert.Equal(ScopeStatus.Active, applicabilityStatus.Value!.Status);
    }

    private static string BuildRuleSetJson(string version, string actionValue = "Y")
        => "{\"version\":\"" + version + "\",\"schemaVersion\":\"1.0\",\"rules\":[{" +
           "\"ruleId\":\"R1\",\"priority\":10," +
           "\"condition\":{\"$type\":\"comparison\",\"left\":{\"$type\":\"field\",\"path\":\"A\"}," +
           "\"operator\":\"Equal\",\"right\":{\"$type\":\"literal\",\"value\":\"X\"}}," +
           "\"actions\":[{\"targetParameter\":\"B\",\"value\":{\"$type\":\"literal\",\"value\":\"" + actionValue + "\"}}]}]}";

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }

    private sealed class FakeUnitOfWork : IUnitOfWork
    {
        public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);
        public Task<T> ExecuteInTransactionAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken = default)
            => action(cancellationToken);
        public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> action, CancellationToken cancellationToken = default)
            => await action(cancellationToken);
    }

    private sealed class InMemoryPublicationRepository : IRuleSetPublicationRepository
    {
        private readonly Dictionary<Guid, RuleSetPublication> _items = new();
        public ValueTask<RuleSetPublication?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id, out var item) ? item : null);
        public ValueTask AddAsync(RuleSetPublication entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(RuleSetPublication entity) => _items[entity.Id] = entity;
        public void Remove(RuleSetPublication entity) => _items.Remove(entity.Id);
        public Task<RuleSetPublication?> GetByReferenceAsync(string reference, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.Values.FirstOrDefault(item =>
                string.Equals(item.Reference, reference.Trim(), StringComparison.OrdinalIgnoreCase)));
        public Task<RuleSetPublication?> GetActiveAsync(
            RuleSetScopeType scopeType,
            string? scopeKey,
            CancellationToken cancellationToken = default)
        {
            var normalizedKey = scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty;
            return Task.FromResult(_items.Values.FirstOrDefault(item =>
                item.ScopeType == scopeType &&
                string.Equals(item.ScopeKey, normalizedKey, StringComparison.OrdinalIgnoreCase) &&
                item.Status == RuleSetPublicationStatus.Active));
        }
        public Task<bool> ExistsReferenceAsync(string reference, CancellationToken cancellationToken = default)
            => Task.FromResult(_items.Values.Any(item =>
                string.Equals(item.Reference, reference.Trim(), StringComparison.OrdinalIgnoreCase)));
    
        public Task<IReadOnlyList<RuleSetPublication>> ListAsync(
            RuleSetScopeType? scopeType = null,
            string? scopeKey = null,
            RuleSetPublicationStatus? status = null,
            CancellationToken cancellationToken = default)
        {
            IEnumerable<RuleSetPublication> query = _items.Values;
            if (scopeType.HasValue)
                query = query.Where(item => item.ScopeType == scopeType.Value);
            if (!string.IsNullOrWhiteSpace(scopeKey))
                query = query.Where(item => string.Equals(item.ScopeKey, scopeKey.Trim(), StringComparison.OrdinalIgnoreCase));
            if (status.HasValue)
                query = query.Where(item => item.Status == status.Value);
            return Task.FromResult<IReadOnlyList<RuleSetPublication>>(query.ToArray());
        }
}

    private sealed class InMemoryBindingRepository : ITestItemStandardBindingRepository
    {
        private readonly Dictionary<Guid, TestItemStandardBinding> _items = new();
        public ValueTask<TestItemStandardBinding?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id, out var item) ? item : null);
        public ValueTask AddAsync(TestItemStandardBinding entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(TestItemStandardBinding entity) => _items[entity.Id] = entity;
        public void Remove(TestItemStandardBinding entity) => _items.Remove(entity.Id);
        public Task<bool> ExistsAsync(
            TestItemId testItemId,
            StandardId? standardId,
            StandardFamilyId? standardFamilyId,
            CancellationToken cancellationToken = default)
            => Task.FromResult(_items.Values.Any(item =>
                item.TestItemId.Equals(testItemId) &&
                Equals(item.StandardId, standardId) &&
                Equals(item.StandardFamilyId, standardFamilyId)));
        public Task<IReadOnlyList<TestItemStandardBinding>> ListByTestItemAsync(
            TestItemId testItemId,
            CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TestItemStandardBinding>>(
                _items.Values.Where(item => item.TestItemId.Equals(testItemId)).ToArray());
        public Task<IReadOnlyList<TestItemStandardBinding>> ListAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TestItemStandardBinding>>(_items.Values.ToArray());
    }

    private sealed class InMemoryRequirementPolicyRepository : IRequirementPolicyRepository
    {
        private readonly Dictionary<Guid, RequirementPolicy> _items = new();
        public ValueTask<RequirementPolicy?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id, out var item) ? item : null);
        public ValueTask AddAsync(RequirementPolicy entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(RequirementPolicy entity) => _items[entity.Id] = entity;
        public void Remove(RequirementPolicy entity) => _items.Remove(entity.Id);
        public Task<bool> ExistsByKeyAsync(
            RuleSetScopeType scopeType,
            string? scopeKey,
            string policyKey,
            CancellationToken cancellationToken = default)
        {
            var normalizedScopeKey = scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty;
            return Task.FromResult(_items.Values.Any(item =>
                item.ScopeType == scopeType &&
                string.Equals(item.ScopeKey, normalizedScopeKey, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.PolicyKey, policyKey.Trim(), StringComparison.OrdinalIgnoreCase)));
        }
        public Task<IReadOnlyList<RequirementPolicy>> ListByScopeAsync(
            RuleSetScopeType scopeType,
            string? scopeKey,
            CancellationToken cancellationToken = default)
        {
            var normalizedScopeKey = scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty;
            return Task.FromResult<IReadOnlyList<RequirementPolicy>>(
                _items.Values.Where(item =>
                    item.ScopeType == scopeType &&
                    string.Equals(item.ScopeKey, normalizedScopeKey, StringComparison.OrdinalIgnoreCase)).ToArray());
        }
        public Task<IReadOnlyList<RequirementPolicy>> ListAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RequirementPolicy>>(_items.Values.ToArray());
    }

    private sealed class InMemoryApplicabilityPolicyRepository : IApplicabilityPolicyRepository
    {
        private readonly Dictionary<Guid, ApplicabilityPolicy> _items = new();
        public ValueTask<ApplicabilityPolicy?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_items.TryGetValue(id, out var item) ? item : null);
        public ValueTask AddAsync(ApplicabilityPolicy entity, CancellationToken cancellationToken = default)
        {
            _items[entity.Id] = entity;
            return ValueTask.CompletedTask;
        }
        public void Update(ApplicabilityPolicy entity) => _items[entity.Id] = entity;
        public void Remove(ApplicabilityPolicy entity) => _items.Remove(entity.Id);
        public Task<bool> ExistsByKeyVersionAsync(
            RuleSetScopeType scopeType,
            string? scopeKey,
            string policyKey,
            string version,
            CancellationToken cancellationToken = default)
        {
            var normalizedScopeKey = scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty;
            return Task.FromResult(_items.Values.Any(item =>
                item.ScopeType == scopeType &&
                string.Equals(item.ScopeKey, normalizedScopeKey, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.PolicyKey, policyKey.Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(item.Version, version.Trim(), StringComparison.Ordinal)));
        }
        public Task<IReadOnlyList<ApplicabilityPolicy>> ListByScopeAsync(
            RuleSetScopeType scopeType,
            string? scopeKey,
            CancellationToken cancellationToken = default)
        {
            var normalizedScopeKey = scopeType == RuleSetScopeType.Global ? string.Empty : scopeKey?.Trim() ?? string.Empty;
            return Task.FromResult<IReadOnlyList<ApplicabilityPolicy>>(
                _items.Values.Where(item =>
                    item.ScopeType == scopeType &&
                    string.Equals(item.ScopeKey, normalizedScopeKey, StringComparison.OrdinalIgnoreCase)).ToArray());
        }
        public Task<IReadOnlyList<ApplicabilityPolicy>> ListAllAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ApplicabilityPolicy>>(_items.Values.ToArray());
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

using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 中性配置导入服务：按 Host 严格 ID 规范校验并导入参数定义、测试项、标准/标准族、
/// 买家套餐与规则集发布快照；支持 dry-run 与幂等跳过，Host 不感知旧数据库。
/// </summary>
public sealed class ConfigurationImportService : IConfigurationImportService
{
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly ITestItemRepository _testItems;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IStandardRepository _standards;
    private readonly IBuyerRepository _buyers;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IClock _clock;

    /// <summary>注入配置仓储、工作单元与时钟。</summary>
    public ConfigurationImportService(
        IParamDefinitionRepository paramDefinitions,
        ITestItemRepository testItems,
        IStandardFamilyRepository standardFamilies,
        IStandardRepository standards,
        IBuyerRepository buyers,
        IRuleSetPublicationRepository publications,
        IUnitOfWork unitOfWork,
        IClock clock)
    {
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <inheritdoc />
    public async Task<Result<ConfigurationImportReport>> DryRunAsync(
        ConfigurationImportRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Result<ConfigurationImportReport>.Fail(
                HostErrorCodes.InvalidRequest,
                "Configuration import request is required.");

        var plan = await BuildPlanAsync(request, cancellationToken);
        return Result<ConfigurationImportReport>.Ok(BuildReport(plan, dryRun: true));
    }

    /// <inheritdoc />
    public async Task<Result<ConfigurationImportReport>> ApplyAsync(
        ConfigurationImportRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Result<ConfigurationImportReport>.Fail(
                HostErrorCodes.InvalidRequest,
                "Configuration import request is required.");

        var plan = await BuildPlanAsync(request, cancellationToken);
        if (plan.Items.Any(item => item.Status == ConfigurationImportItemStatus.Error))
        {
            return Result<ConfigurationImportReport>.Ok(BuildReport(plan, dryRun: false));
        }

        foreach (var entity in plan.ParamDefinitions)
            await _paramDefinitions.AddAsync(entity, cancellationToken);
        foreach (var entity in plan.TestItems)
            await _testItems.AddAsync(entity, cancellationToken);
        foreach (var entity in plan.StandardFamilies)
            await _standardFamilies.AddAsync(entity, cancellationToken);
        foreach (var entity in plan.Standards)
            await _standards.AddAsync(entity, cancellationToken);
        foreach (var entity in plan.Buyers)
            await _buyers.AddAsync(entity, cancellationToken);
        foreach (var entity in plan.RuleSetPublications)
            await _publications.AddAsync(entity, cancellationToken);

        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return Result<ConfigurationImportReport>.Ok(BuildReport(plan, dryRun: false));
    }

    private ConfigurationImportReport BuildReport(ImportPlan plan, bool dryRun)
    {
        var planned = plan.Items.Count(item => item.Status == ConfigurationImportItemStatus.Planned);
        var errors = plan.Items.Count(item => item.Status == ConfigurationImportItemStatus.Error);
        var warnings = plan.Items.Count(item => item.Status == ConfigurationImportItemStatus.Warning);
        var skipped = plan.Items.Count(item => item.Status == ConfigurationImportItemStatus.SkippedExisting);
        var applied = dryRun ? 0 : (errors == 0 ? planned : 0);
        var items = plan.Items
            .Select(item => !dryRun && errors == 0 && item.Status == ConfigurationImportItemStatus.Planned
                ? item with { Status = ConfigurationImportItemStatus.Applied }
                : item)
            .ToArray();

        return new ConfigurationImportReport(
            DryRun: dryRun,
            CanApply: errors == 0,
            PlannedCount: planned,
            AppliedCount: applied,
            SkippedCount: skipped,
            WarningCount: warnings,
            ErrorCount: errors,
            Items: items,
            Issues: plan.Issues.ToArray());
    }

    private async Task<ImportPlan> BuildPlanAsync(
        ConfigurationImportRequest request,
        CancellationToken cancellationToken)
    {
        var plan = new ImportPlan();

        await ImportParamDefinitionsAsync(request, plan, cancellationToken);
        await ImportTestItemsAsync(request, plan, cancellationToken);
        await ImportStandardFamiliesAsync(request, plan, cancellationToken);
        await ImportStandardsAsync(request, plan, cancellationToken);
        await ImportBuyersAsync(request, plan, cancellationToken);
        await ImportPublicationsAsync(request, plan, cancellationToken);

        return plan;
    }

    private async Task ImportParamDefinitionsAsync(
        ConfigurationImportRequest request,
        ImportPlan plan,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dto in request.ParamDefinitions ?? Array.Empty<ImportParamDefinition>())
        {
            var key = dto?.ParamName?.Trim() ?? string.Empty;
            if (!ValidateKey(key, "ParamDefinition", plan, seen))
                continue;

            try
            {
                if (await _paramDefinitions.ExistsByNameAsync(key, cancellationToken))
                {
                    plan.Items.Add(new ConfigurationImportItemResult(
                        "ParamDefinition", key, ConfigurationImportItemStatus.SkippedExisting, "Already exists in Host."));
                    continue;
                }

                var entity = ParamDefinition.Create(
                    ParamDefinitionId.Create(dto!.ParamName),
                    dto.ValueType,
                    dto.DisplayName,
                    dto.Description,
                    dto.Unit,
                    dto.Precision,
                    dto.AllowedValues);
                switch (dto.Status)
                {
                    case ParamDefinitionStatus.Active:
                        entity.Activate();
                        break;
                    case ParamDefinitionStatus.Deprecated:
                        entity.Deprecate();
                        break;
                }

                plan.ParamDefinitions.Add(entity);
                plan.Items.Add(new ConfigurationImportItemResult(
                    "ParamDefinition", key, ConfigurationImportItemStatus.Planned));
            }
            catch (DomainException ex)
            {
                AddError(plan, "ParamDefinition", key, ConfigurationImportIssueCodes.InvalidEntity, ex.Message);
            }
        }
    }

    private async Task ImportTestItemsAsync(
        ConfigurationImportRequest request,
        ImportPlan plan,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dto in request.TestItems ?? Array.Empty<ImportTestItem>())
        {
            var key = dto?.TestItemId?.Trim() ?? string.Empty;
            if (!ValidateKey(key, "TestItem", plan, seen))
                continue;

            try
            {
                var id = TestItemId.Create(dto!.TestItemId);
                if (await _testItems.GetByIdAsync(id, cancellationToken) is not null)
                {
                    plan.Items.Add(new ConfigurationImportItemResult(
                        "TestItem", key, ConfigurationImportItemStatus.SkippedExisting, "Already exists in Host."));
                    continue;
                }

                var entity = TestItem.Create(
                    id,
                    dto.NameEn,
                    dto.NameChn,
                    dto.Description,
                    dto.Group,
                    dto.IsFeasible,
                    dto.Status);

                foreach (var group in dto.RequirementGroups ?? Array.Empty<ImportRequirementGroup>())
                {
                    if (group is null || string.IsNullOrWhiteSpace(group.GroupKey))
                    {
                        plan.Items.Add(new ConfigurationImportItemResult(
                            "TestItem", key, ConfigurationImportItemStatus.Warning,
                            "A requirement group without GroupKey was skipped."));
                        plan.Issues.Add(new ConfigurationImportIssue(
                            ConfigurationImportIssueCodes.InvalidEntity,
                            "Requirement group must have a non-empty GroupKey.",
                            key));
                        continue;
                    }

                    entity.AddRequirementGroup(
                        group.GroupKey,
                        group.DisplayName,
                        group.Role,
                        group.ActivationConditionJson,
                        group.RequiredCapabilities);

                    foreach (var requirement in group.Requirements ?? Array.Empty<ImportTestItemRequirement>())
                    {
                        if (requirement is null || string.IsNullOrWhiteSpace(requirement.ParamName))
                            continue;

                        entity.AddRequirement(
                            group.GroupKey,
                            requirement.ParamName,
                            requirement.IsRequired,
                            requirement.MissingPolicy,
                            requirement.DefaultValue,
                            requirement.SourcePreference,
                            requirement.IsSealed,
                            requirement.SourcePrecedence,
                            requirement.IsEligibleAsCondition);
                    }
                }

                plan.TestItems.Add(entity);
                plan.Items.Add(new ConfigurationImportItemResult(
                    "TestItem", key, ConfigurationImportItemStatus.Planned));
            }
            catch (DomainException ex)
            {
                AddError(plan, "TestItem", key, ConfigurationImportIssueCodes.InvalidEntity, ex.Message);
            }
        }
    }

    private async Task ImportStandardFamiliesAsync(
        ConfigurationImportRequest request,
        ImportPlan plan,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dto in request.StandardFamilies ?? Array.Empty<ImportStandardFamily>())
        {
            var key = dto?.StandardFamilyId?.Trim() ?? string.Empty;
            if (!ValidateKey(key, "StandardFamily", plan, seen))
                continue;

            try
            {
                var id = StandardFamilyId.Create(dto!.StandardFamilyId);
                if (await _standardFamilies.GetByIdAsync(id, cancellationToken) is not null)
                {
                    plan.Items.Add(new ConfigurationImportItemResult(
                        "StandardFamily", key, ConfigurationImportItemStatus.SkippedExisting, "Already exists in Host."));
                    continue;
                }

                var entity = StandardFamily.Create(
                    id,
                    dto.Name,
                    dto.Description,
                    dto.RuleSetRef,
                    dto.Status,
                    dto.ProvidedCapabilities,
                    dto.SourcePriority);

                ApplyContributions(entity.SetContribution, dto.Contributions, null);
                plan.StandardFamilies.Add(entity);
                plan.Items.Add(new ConfigurationImportItemResult(
                    "StandardFamily", key, ConfigurationImportItemStatus.Planned));
            }
            catch (DomainException ex)
            {
                AddError(plan, "StandardFamily", key, ConfigurationImportIssueCodes.InvalidEntity, ex.Message);
            }
        }
    }

    private async Task ImportStandardsAsync(
        ConfigurationImportRequest request,
        ImportPlan plan,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var requestedFamilyIds = new HashSet<string>(
            (request.StandardFamilies ?? Array.Empty<ImportStandardFamily>())
                .Where(item => item is not null && !string.IsNullOrWhiteSpace(item.StandardFamilyId))
                .Select(item => item.StandardFamilyId.Trim()),
            StringComparer.OrdinalIgnoreCase);

        foreach (var dto in request.Standards ?? Array.Empty<ImportStandard>())
        {
            var key = dto?.StandardId?.Trim() ?? string.Empty;
            if (!ValidateKey(key, "Standard", plan, seen))
                continue;

            try
            {
                var id = StandardId.Create(dto!.StandardId);
                if (await _standards.GetByIdAsync(id, cancellationToken) is not null)
                {
                    plan.Items.Add(new ConfigurationImportItemResult(
                        "Standard", key, ConfigurationImportItemStatus.SkippedExisting, "Already exists in Host."));
                    continue;
                }

                StandardFamilyId? familyId = null;
                if (!string.IsNullOrWhiteSpace(dto.FamilyId))
                {
                    var normalizedFamilyId = dto.FamilyId.Trim();
                    if (!requestedFamilyIds.Contains(normalizedFamilyId) &&
                        await _standardFamilies.GetByIdAsync(
                            StandardFamilyId.Create(normalizedFamilyId),
                            cancellationToken) is null)
                    {
                        AddError(
                            plan,
                            "Standard",
                            key,
                            ConfigurationImportIssueCodes.MissingReference,
                            $"Standard family '{normalizedFamilyId}' was not found in the import request or Host database.");
                        continue;
                    }

                    familyId = StandardFamilyId.Create(normalizedFamilyId);
                }

                var entity = Standard.Create(
                    id,
                    dto.Name,
                    familyId,
                    dto.Description,
                    dto.RuleSetRef,
                    dto.Status,
                    dto.ProvidedCapabilities,
                    dto.SourcePriority,
                    dto.StandardCode);

                ApplyContributions(entity.SetContribution, dto.Contributions, null);
                plan.Standards.Add(entity);
                plan.Items.Add(new ConfigurationImportItemResult(
                    "Standard", key, ConfigurationImportItemStatus.Planned));
            }
            catch (DomainException ex)
            {
                AddError(plan, "Standard", key, ConfigurationImportIssueCodes.InvalidEntity, ex.Message);
            }
        }
    }

    private async Task ImportBuyersAsync(
        ConfigurationImportRequest request,
        ImportPlan plan,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dto in request.Buyers ?? Array.Empty<ImportBuyer>())
        {
            var key = dto?.BuyerId?.Trim() ?? string.Empty;
            if (!ValidateKey(key, "Buyer", plan, seen))
                continue;

            try
            {
                var id = BuyerId.Create(dto!.BuyerId);
                if (await _buyers.GetByIdAsync(id, cancellationToken) is not null)
                {
                    plan.Items.Add(new ConfigurationImportItemResult(
                        "Buyer", key, ConfigurationImportItemStatus.SkippedExisting, "Already exists in Host."));
                    continue;
                }

                var entity = Buyer.Create(
                    id,
                    dto.Name,
                    dto.Description,
                    dto.Status,
                    dto.DefaultPackageSelectionPolicy);

                foreach (var package in dto.Packages ?? Array.Empty<ImportBuyerPackage>())
                {
                    if (package is null || string.IsNullOrWhiteSpace(package.PackageId))
                    {
                        AddError(
                            plan,
                            "Buyer",
                            key,
                            ConfigurationImportIssueCodes.InvalidEntity,
                            "Buyer package must have a non-empty PackageId.");
                        continue;
                    }

                    var packageId = BuyerPackageId.Create(package.PackageId);
                    entity.AddPackage(
                        packageId,
                        package.MenuName,
                        package.PackageCode,
                        package.Version,
                        package.Status);

                    foreach (var line in package.Lines ?? Array.Empty<ImportPackageLine>())
                    {
                        if (line is null || string.IsNullOrWhiteSpace(line.LineId))
                        {
                            AddError(
                                plan,
                                "Buyer",
                                key,
                                ConfigurationImportIssueCodes.InvalidEntity,
                                $"Package '{packageId.Value}' contains a line without LineId.");
                            continue;
                        }

                        entity.AddPackageLine(
                            packageId,
                            BuyerPackageLineId.Create(line.LineId),
                            string.IsNullOrWhiteSpace(line.TestItemId) ? null : TestItemId.Create(line.TestItemId),
                            string.IsNullOrWhiteSpace(line.StandardFamilyId) ? null : StandardFamilyId.Create(line.StandardFamilyId),
                            string.IsNullOrWhiteSpace(line.StandardId) ? null : StandardId.Create(line.StandardId),
                            line.RuleSetRef,
                            line.Priority,
                            line.IsDefault,
                            line.Description);
                    }
                }

                foreach (var policy in dto.ManualPolicies ?? Array.Empty<ImportBuyerManualPolicy>())
                {
                    if (policy is null || string.IsNullOrWhiteSpace(policy.PolicyKey))
                    {
                        AddError(
                            plan,
                            "Buyer",
                            key,
                            ConfigurationImportIssueCodes.InvalidEntity,
                            "Buyer manual policy must have a non-empty PolicyKey.");
                        continue;
                    }

                    entity.AddManualPolicy(
                        policy.PolicyKey,
                        policy.PolicyType,
                        policy.RuleSetRef,
                        policy.TargetScope,
                        policy.TargetParameters,
                        policy.IsEnabled);
                }

                plan.Buyers.Add(entity);
                plan.Items.Add(new ConfigurationImportItemResult(
                    "Buyer", key, ConfigurationImportItemStatus.Planned));
            }
            catch (DomainException ex)
            {
                AddError(plan, "Buyer", key, ConfigurationImportIssueCodes.InvalidEntity, ex.Message);
            }
        }
    }

    private async Task ImportPublicationsAsync(
        ConfigurationImportRequest request,
        ImportPlan plan,
        CancellationToken cancellationToken)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var dto in request.RuleSetPublications ?? Array.Empty<ImportRuleSetPublication>())
        {
            if (dto is null)
            {
                AddError(plan, "RuleSetPublication", "<null>", ConfigurationImportIssueCodes.InvalidEntity, "Publication entry is null.");
                continue;
            }

            var schemaVersion = string.IsNullOrWhiteSpace(dto.SchemaVersion) ? "1.0" : dto.SchemaVersion.Trim();
            var key = BuildPublicationKey(dto, schemaVersion);
            if (!seen.Add(key))
            {
                AddError(
                    plan,
                    "RuleSetPublication",
                    key,
                    ConfigurationImportIssueCodes.DuplicateKey,
                    $"Duplicate rule set publication reference in import request: '{key}'.");
                continue;
            }

            if (dto.Activate && !dto.Publish)
            {
                AddError(
                    plan,
                    "RuleSetPublication",
                    key,
                    ConfigurationImportIssueCodes.InvalidEntity,
                    "Rule set publication cannot be activated without being published.");
                continue;
            }

            var ruleSetErrors = CoreRuleSetJson.ValidateRuleSet(dto.Version, schemaVersion, dto.RuleSetJson);
            if (ruleSetErrors.Count > 0)
            {
                AddError(
                    plan,
                    "RuleSetPublication",
                    key,
                    ConfigurationImportIssueCodes.InvalidRuleSet,
                    string.Join("; ", ruleSetErrors));
                continue;
            }

            try
            {
                var entity = RuleSetPublication.Create(
                    dto.ScopeType,
                    dto.ScopeKey,
                    dto.Version,
                    schemaVersion,
                    dto.RuleSetJson);
                key = entity.Reference;

                var existing = await _publications.GetByReferenceAsync(entity.Reference, cancellationToken);
                if (existing is not null)
                {
                    if (string.Equals(existing.ContentHash, entity.ContentHash, StringComparison.Ordinal))
                    {
                        plan.Items.Add(new ConfigurationImportItemResult(
                            "RuleSetPublication", key, ConfigurationImportItemStatus.SkippedExisting, "Identical publication already exists."));
                    }
                    else
                    {
                        AddError(
                            plan,
                            "RuleSetPublication",
                            key,
                            ConfigurationImportIssueCodes.ReferenceConflict,
                            $"Publication '{key}' already exists with different content.");
                    }

                    continue;
                }

                if (dto.Activate)
                {
                    var active = await _publications.GetActiveAsync(dto.ScopeType, dto.ScopeKey, cancellationToken);
                    if (active is not null &&
                        !string.Equals(active.Reference, entity.Reference, StringComparison.OrdinalIgnoreCase))
                    {
                        AddError(
                            plan,
                            "RuleSetPublication",
                            key,
                            ConfigurationImportIssueCodes.ActiveScopeConflict,
                            $"Scope '{dto.ScopeType}:{dto.ScopeKey}' already has active publication '{active.Reference}'.");
                        continue;
                    }
                }

                if (dto.Publish)
                    entity.Publish(_clock.UtcNow, dto.Actor);
                if (dto.Activate)
                    entity.Activate(_clock.UtcNow, dto.Actor);

                plan.RuleSetPublications.Add(entity);
                plan.Items.Add(new ConfigurationImportItemResult(
                    "RuleSetPublication", key, ConfigurationImportItemStatus.Planned));
            }
            catch (DomainException ex)
            {
                AddError(plan, "RuleSetPublication", key, ConfigurationImportIssueCodes.InvalidEntity, ex.Message);
            }
        }
    }

    private static void ApplyContributions(
        Func<string, bool, int?, IEnumerable<string>?, bool, bool, object> apply,
        IEnumerable<ImportParameterContribution>? contributions,
        string? _)
    {
        foreach (var contribution in contributions ?? Array.Empty<ImportParameterContribution>())
        {
            if (contribution is null || string.IsNullOrWhiteSpace(contribution.ParamName))
                continue;

            apply(
                contribution.ParamName,
                contribution.IsDefaultProducer,
                contribution.Priority,
                contribution.RequiredInputs,
                contribution.IsSealed,
                contribution.IsEligibleAsCondition);
        }
    }

    private static bool ValidateKey(
        string key,
        string entityType,
        ImportPlan plan,
        HashSet<string> seen)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            AddError(plan, entityType, "", ConfigurationImportIssueCodes.InvalidEntity, $"{entityType} key must not be empty.");
            return false;
        }

        if (!seen.Add(key))
        {
            AddError(
                plan,
                entityType,
                key,
                ConfigurationImportIssueCodes.DuplicateKey,
                $"Duplicate {entityType} key after Host ID normalization: '{key}'.");
            return false;
        }

        return true;
    }

    private static void AddError(
        ImportPlan plan,
        string entityType,
        string key,
        string code,
        string message)
    {
        plan.Items.Add(new ConfigurationImportItemResult(
            entityType, key, ConfigurationImportItemStatus.Error, message));
        plan.Issues.Add(new ConfigurationImportIssue(code, message, key));
    }

    private static string BuildPublicationKey(ImportRuleSetPublication dto, string schemaVersion)
    {
        var version = dto.Version?.Trim() ?? string.Empty;
        var scopeKey = dto.ScopeType == RuleSetScopeType.Global
            ? string.Empty
            : dto.ScopeKey?.Trim() ?? string.Empty;
        return dto.ScopeType == RuleSetScopeType.Global
            ? $"Global@{version}"
            : $"{dto.ScopeType}:{scopeKey}@{version}";
    }

    private sealed class ImportPlan
    {
        public List<ConfigurationImportItemResult> Items { get; } = new();
        public List<ConfigurationImportIssue> Issues { get; } = new();
        public List<ParamDefinition> ParamDefinitions { get; } = new();
        public List<TestItem> TestItems { get; } = new();
        public List<StandardFamily> StandardFamilies { get; } = new();
        public List<Standard> Standards { get; } = new();
        public List<Buyer> Buyers { get; } = new();
        public List<RuleSetPublication> RuleSetPublications { get; } = new();
    }
}

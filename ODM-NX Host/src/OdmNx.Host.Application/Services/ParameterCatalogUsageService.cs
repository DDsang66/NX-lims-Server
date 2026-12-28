using System.Text.Json;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Orchestration;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.ParameterScopes;
using OdmNx.Host.Domain.Aggregates.TestItems;
using OdmNx.Host.Domain.Enums;
using OdmNx.ParamEngine.Core.Expressions;

namespace OdmNx.Host.Application.Services;

/// <summary>
/// 参数目录用途只读视图：汇总需求、贡献、规则集 AST、策略与买家手动策略的引用关系，
/// 派生参数的多角色（产出/需求/外部输入/Host 注入等）与引用来源。
/// </summary>
public sealed class ParameterCatalogUsageService : IParameterCatalogUsageService
{
    private readonly IParamDefinitionRepository _paramDefinitions;
    private readonly ITestItemRepository _testItems;
    private readonly IStandardRepository _standards;
    private readonly IStandardFamilyRepository _standardFamilies;
    private readonly IProcedureProfileRepository _procedureProfiles;
    private readonly IBuyerRepository _buyers;
    private readonly ITestItemStandardBindingRepository _bindings;
    private readonly IRuleSetPublicationRepository _publications;
    private readonly IRequirementPolicyRepository _requirementPolicies;
    private readonly IApplicabilityPolicyRepository _applicabilityPolicies;

    /// <summary>注入配置仓储与策略仓储。</summary>
    public ParameterCatalogUsageService(
        IParamDefinitionRepository paramDefinitions,
        ITestItemRepository testItems,
        IStandardRepository standards,
        IStandardFamilyRepository standardFamilies,
        IProcedureProfileRepository procedureProfiles,
        IBuyerRepository buyers,
        ITestItemStandardBindingRepository bindings,
        IRuleSetPublicationRepository publications,
        IRequirementPolicyRepository requirementPolicies,
        IApplicabilityPolicyRepository applicabilityPolicies)
    {
        _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
        _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
        _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
        _procedureProfiles = procedureProfiles ?? throw new ArgumentNullException(nameof(procedureProfiles));
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _bindings = bindings ?? throw new ArgumentNullException(nameof(bindings));
        _publications = publications ?? throw new ArgumentNullException(nameof(publications));
        _requirementPolicies = requirementPolicies ?? throw new ArgumentNullException(nameof(requirementPolicies));
        _applicabilityPolicies = applicabilityPolicies ?? throw new ArgumentNullException(nameof(applicabilityPolicies));
    }

    /// <inheritdoc />
    public async Task<Result<ParameterCatalogUsageDto>> GetOverviewAsync(
        ParameterCatalogUsageQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        query ??= new ParameterCatalogUsageQuery();

        ParameterUsageRole? roleFilter = null;
        if (!string.IsNullOrWhiteSpace(query.Role))
        {
            if (!Enum.TryParse<ParameterUsageRole>(query.Role.Trim(), true, out var parsedRole) ||
                !Enum.IsDefined(parsedRole))
            {
                return Result<ParameterCatalogUsageDto>.Fail(
                    HostErrorCodes.InvalidRequest,
                    $"Unsupported parameter usage role '{query.Role}'.");
            }

            roleFilter = parsedRole;
        }

        ParamDefinitionStatus? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse<ParamDefinitionStatus>(query.Status.Trim(), true, out var parsedStatus) ||
                !Enum.IsDefined(parsedStatus))
            {
                return Result<ParameterCatalogUsageDto>.Fail(
                    HostErrorCodes.InvalidRequest,
                    $"Unsupported param definition status '{query.Status}'.");
            }

            statusFilter = parsedStatus;
        }

        var definitions = await _paramDefinitions.ListAsync(cancellationToken);
        var testItems = await _testItems.ListAsync(cancellationToken);
        var standards = await _standards.ListAsync(cancellationToken);
        var families = await _standardFamilies.ListAsync(cancellationToken);
        var profiles = await _procedureProfiles.ListAsync(cancellationToken);
        var buyers = await _buyers.ListAsync(cancellationToken);
        var bindings = await _bindings.ListAllAsync(cancellationToken);
        var requirementPolicies = await _requirementPolicies.ListAllAsync(cancellationToken);
        var applicabilityPolicies = await _applicabilityPolicies.ListAllAsync(cancellationToken);
        var publications = await _publications.ListAsync(null, null, null, cancellationToken);

        var accumulators = definitions.ToDictionary(
            definition => definition.ParamName,
            _ => new Accumulator(),
            StringComparer.OrdinalIgnoreCase);

        Accumulator? Find(string? paramName)
        {
            if (string.IsNullOrWhiteSpace(paramName))
                return null;
            return accumulators.TryGetValue(paramName.Trim(), out var accumulator) ? accumulator : null;
        }

        void AddProduced(
            string? paramName,
            string sourceType,
            string sourceKey,
            string detail,
            string? status,
            ParameterUsageRole role)
        {
            var accumulator = Find(paramName);
            if (accumulator is null)
                return;

            accumulator.Roles.Add(role);
            accumulator.Produced.Add(new ParameterUsageReferenceDto(sourceType, sourceKey, detail, status));
        }

        void AddConsumed(string? rawPath, string sourceType, string sourceKey, string detail, string? status)
        {
            var path = rawPath?.Trim();
            if (string.IsNullOrEmpty(path))
                return;

            if (path.StartsWith("CapabilityProvider.", StringComparison.OrdinalIgnoreCase))
                return;

            var isHostInjected = string.Equals(path, "MenuName", StringComparison.OrdinalIgnoreCase) ||
                                 path.StartsWith("Manual.", StringComparison.OrdinalIgnoreCase);
            var root = path.Contains('.') ? path[..path.IndexOf('.')] : path;
            var accumulator = Find(root);
            if (accumulator is null)
                return;

            accumulator.Consumed.Add(new ParameterUsageReferenceDto(sourceType, sourceKey, $"{detail}: {path}", status));
            if (isHostInjected)
            {
                accumulator.Roles.Add(ParameterUsageRole.HostInjected);
            }
            else
            {
                accumulator.ConsumedExternal = true;
            }
        }

        // 1) TestItem 需求 + 需求组激活条件
        foreach (var testItem in testItems)
        {
            var status = testItem.Status.ToString();
            foreach (var group in testItem.RequirementGroups)
            {
                foreach (var requirement in group.Requirements)
                {
                    var accumulator = Find(requirement.ParamName);
                    if (accumulator is null)
                        continue;

                    accumulator.Roles.Add(ParameterUsageRole.RequirementOutput);
                    accumulator.Required.Add(new ParameterRequirementReferenceDto(
                        testItem.Id.Value,
                        group.GroupKey,
                        requirement.MissingPolicy.ToString(),
                        requirement.IsRequired,
                        requirement.DefaultValue,
                        requirement.IsSealed,
                        requirement.IsEligibleAsCondition,
                        requirement.SourcePreference));
                }

                foreach (var path in DeserializeConditionPaths(group.ActivationConditionJson))
                {
                    AddConsumed(
                        path,
                        "TestItem",
                        testItem.Id.Value,
                        $"RequirementGroup.{group.GroupKey}.ActivationCondition",
                        status);
                }
            }
        }

        // 2) 标准族 / 标准 / ProcedureProfile 参数贡献
        AddContributions(
            "StandardFamily",
            families.Select(item => (Key: item.Id.Value, item.Status, Contributions: item.ProvidedParameters)));
        AddContributions(
            "Standard",
            standards.Select(item => (Key: item.Id.Value, item.Status, Contributions: item.ProvidedParameters)));
        AddContributions(
            "ProcedureProfile",
            profiles.Select(item => (Key: item.Id.Value, item.Status, Contributions: item.ProvidedParameters)));

        // 3) 绑定额外需求
        foreach (var binding in bindings)
        {
            var status = binding.Status.ToString();
            foreach (var requirement in binding.ExtraParameterRequirements)
            {
                var accumulator = Find(requirement.ParamName);
                if (accumulator is null)
                    continue;

                accumulator.Roles.Add(ParameterUsageRole.RequirementOutput);
                accumulator.Required.Add(new ParameterRequirementReferenceDto(
                    binding.TestItemId.Value,
                    $"Binding:{binding.StandardId?.Value ?? binding.StandardFamilyId?.Value}",
                    requirement.MissingPolicy.ToString(),
                    requirement.IsRequired,
                    requirement.DefaultValue,
                    requirement.IsSealed,
                    requirement.IsEligibleAsCondition,
                    requirement.SourcePreference));
            }

            _ = status;
        }

        // 4) 买家的手动策略
        foreach (var buyer in buyers)
        {
            foreach (var policy in buyer.ManualPolicies.Where(item => item.IsEnabled))
            {
                if (policy.PolicyType == BuyerManualPolicyType.OverrideRuleSet)
                {
                    foreach (var target in policy.TargetParameters)
                    {
                        AddProduced(
                            target,
                            "BuyerManualPolicy",
                            $"{buyer.Id.Value}/{policy.PolicyKey}",
                            $"TargetParameters ({policy.RuleSetRef})",
                            "Enabled",
                            ParameterUsageRole.LayerOutput);
                    }
                }
            }
        }

        // 5) 适用性策略条件
        foreach (var policy in applicabilityPolicies)
        {
            var status = policy.Status.ToString();
            foreach (var path in DeserializeConditionPaths(policy.ConditionJson))
            {
                AddConsumed(
                    path,
                    "ApplicabilityPolicy",
                    policy.Id.ToString(),
                    $"PolicyKey={policy.PolicyKey}; Condition",
                    status);
            }
        }

        // 6) 规则集发布快照 AST（区分控制层策略产出与普通层产出）
        var controlPublicationIds = requirementPolicies
            .Select(policy => policy.RuleSetPublicationId)
            .ToHashSet();
        var controlReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var publication in publications)
        {
            if (controlPublicationIds.Contains(publication.Id))
                controlReferences.Add(publication.Reference);
        }

        foreach (var buyer in buyers)
        {
            foreach (var policy in buyer.ManualPolicies.Where(item =>
                         item.IsEnabled && item.PolicyType == BuyerManualPolicyType.RequirementPolicy &&
                         !string.IsNullOrWhiteSpace(item.RuleSetRef)))
            {
                controlReferences.Add(policy.RuleSetRef.Trim());
            }
        }

        foreach (var publication in publications)
        {
            if (!CoreRuleSetJson.TryDeserializeRuleSet(publication.RuleSetJson, out var snapshot, out _))
                continue;

            var isControl = controlReferences.Contains(publication.Reference);
            var status = publication.Status.ToString();
            var usage = ConditionFieldPathExtractor.Extract(snapshot!);

            foreach (var target in usage.AssignedTargets)
            {
                AddProduced(
                    target,
                    "RuleSetPublication",
                    publication.Reference,
                    $"RuleActions ({publication.ScopeType}:{publication.ScopeKey})",
                    status,
                    isControl ? ParameterUsageRole.PolicyDerived : ParameterUsageRole.LayerOutput);
            }

            foreach (var path in usage.ConditionPaths)
            {
                AddConsumed(
                    path,
                    "RuleSetPublication",
                    publication.Reference,
                    $"Condition ({publication.ScopeType}:{publication.ScopeKey})",
                    status);
            }

            foreach (var path in usage.ActionValuePaths)
            {
                AddConsumed(
                    path,
                    "RuleSetPublication",
                    publication.Reference,
                    $"ActionValue ({publication.ScopeType}:{publication.ScopeKey})",
                    status);
            }
        }

        // 7) 汇总角色并过滤
        var keyword = string.IsNullOrWhiteSpace(query.Keyword) ? null : query.Keyword.Trim();
        var items = new List<ParameterCatalogEntryUsageDto>();
        foreach (var definition in definitions)
        {
            var accumulator = accumulators[definition.ParamName];
            if (accumulator.ConsumedExternal &&
                !accumulator.Roles.Contains(ParameterUsageRole.LayerOutput) &&
                !accumulator.Roles.Contains(ParameterUsageRole.PolicyDerived))
            {
                accumulator.Roles.Add(ParameterUsageRole.ExternalInput);
            }

            if (accumulator.Roles.Count == 0)
                accumulator.Roles.Add(ParameterUsageRole.Unreferenced);

            if (roleFilter is not null && !accumulator.Roles.Contains(roleFilter.Value))
                continue;
            if (statusFilter is not null && definition.Status != statusFilter.Value)
                continue;
            if (keyword is not null &&
                !definition.ParamName.Contains(keyword, StringComparison.OrdinalIgnoreCase) &&
                !definition.DisplayName.Contains(keyword, StringComparison.OrdinalIgnoreCase) &&
                !(definition.Description ?? string.Empty).Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            items.Add(new ParameterCatalogEntryUsageDto(
                definition.ParamName,
                definition.ValueType,
                definition.Unit,
                definition.Precision,
                definition.DisplayName,
                definition.Description,
                definition.Status,
                accumulator.Roles.OrderBy(role => role).ToArray(),
                DistinctReferences(accumulator.Produced),
                DistinctReferences(accumulator.Consumed),
                accumulator.Required
                    .OrderBy(item => item.TestItemId, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(item => item.GroupKey, StringComparer.OrdinalIgnoreCase)
                    .ToArray()));
        }

        return Result<ParameterCatalogUsageDto>.Ok(
            new ParameterCatalogUsageDto(items, items.Count));

        void AddContributions(
            string sourceType,
            IEnumerable<(string Key, ScopeStatus Status, IReadOnlyList<StandardParameterContribution> Contributions)> sources)
        {
            foreach (var source in sources)
            {
                var status = source.Status.ToString();
                foreach (var contribution in source.Contributions)
                {
                    AddProduced(
                        contribution.ParamName,
                        sourceType,
                        source.Key,
                        "ProvidedParameters",
                        status,
                        ParameterUsageRole.LayerOutput);

                    foreach (var input in contribution.RequiredInputs)
                    {
                        AddConsumed(
                            input,
                            sourceType,
                            source.Key,
                            $"RequiredInputs({contribution.ParamName})",
                            status);
                    }
                }
            }
        }
    }

    private static IReadOnlyList<ParameterUsageReferenceDto> DistinctReferences(
        IEnumerable<ParameterUsageReferenceDto> references)
        => references
            .GroupBy(
                item => string.Join(
                    "|",
                    item.SourceType.ToLowerInvariant(),
                    item.SourceKey.ToLowerInvariant(),
                    item.Detail.ToLowerInvariant(),
                    item.Status?.ToLowerInvariant() ?? string.Empty),
                StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderBy(item => item.SourceType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.SourceKey, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.Detail, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static IReadOnlyList<string> DeserializeConditionPaths(string? conditionJson)
    {
        if (string.IsNullOrWhiteSpace(conditionJson))
            return Array.Empty<string>();

        try
        {
            var node = JsonSerializer.Deserialize<ConditionNode>(conditionJson, CoreRuleSetJson.Options);
            return node is null
                ? Array.Empty<string>()
                : ConditionFieldPathExtractor.ExtractConditionPaths(node);
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
        catch (NotSupportedException)
        {
            return Array.Empty<string>();
        }
    }

    private sealed class Accumulator
    {
        public HashSet<ParameterUsageRole> Roles { get; } = new();
        public List<ParameterUsageReferenceDto> Produced { get; } = new();
        public List<ParameterUsageReferenceDto> Consumed { get; } = new();
        public List<ParameterRequirementReferenceDto> Required { get; } = new();
        public bool ConsumedExternal { get; set; }
    }
}

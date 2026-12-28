using System.Text.Json;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Demo
{
    /// <summary>
    /// Cycle 0 演示 Seed：通过 Host 原生 Catalog/Rule 配置端口创建 Pilling 演示数据并发布激活规则。
    /// 不依赖旧 ConditionPattern 转换，可重复调用（已存在项跳过）。
    /// </summary>
    internal sealed class OdmNxDemoSeedService : IOdmNxDemoSeedService
    {
        internal const string DemoStandardId = "SFL_NB_CFT_10004";
        internal const string DemoStandardCode = "ISO 12945-1:2020";

        private readonly IOdmNxCatalogConfigPort _catalog;
        private readonly IOdmNxRuleConfigPort _rules;
        private readonly IOdmNxPolicyConfigPort _policies;

        public OdmNxDemoSeedService(
            IOdmNxCatalogConfigPort catalog,
            IOdmNxRuleConfigPort rules,
            IOdmNxPolicyConfigPort policies)
        {
            _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _policies = policies ?? throw new ArgumentNullException(nameof(policies));
        }

        public async Task<OldShare.Result<OdmNxDemoSeedReport>> SeedPillingDemoAsync(CancellationToken ct = default)
        {
            var steps = new List<OdmNxDemoSeedStep>();
            var hasError = false;

            // 1. ParamDefinitions
            hasError |= !await EnsureParamAsync("PillingCycle", "Number", "Pilling Cycle", "revs", steps, ct);
            hasError |= !await EnsureParamAsync("Mode", "String", "Mode", null, steps, ct);
            hasError |= !await EnsureParamAsync("BuyerCode", "String", "Buyer Code", null, steps, ct);
            hasError |= !await EnsureParamAsync("FiberContent", "List", "Fiber Content", null, steps, ct);

            // 2. TestItem + requirements
            var testItem = await _catalog.GetTestItemAsync("PFO_008", ct);
            if (testItem.IsSuccess)
            {
                steps.Add(new OdmNxDemoSeedStep("TestItem:PFO_008", "skipped", "Already exists."));
            }
            else
            {
                var created = await _catalog.CreateTestItemAsync(
                    new OdmNxCreateTestItemRequest(
                        "PFO_008",
                        "Pilling Resistance",
                        "织物起球",
                        "Cycle 0 demo test item",
                        "Physics",
                        true,
                        "Active"),
                    ct);
                if (created.IsFailure)
                {
                    hasError = true;
                    steps.Add(new OdmNxDemoSeedStep("TestItem:PFO_008", "error", created.Error));
                }
                else
                {
                    steps.Add(new OdmNxDemoSeedStep("TestItem:PFO_008", "created"));
                    hasError |= !await EnsureGroupAndRequirementsAsync(steps, ct);
                }
            }

            // 3. StandardFamily
            var family = await _catalog.GetStandardFamilyAsync("ISO-12945", ct);
            if (family.IsSuccess)
            {
                steps.Add(new OdmNxDemoSeedStep("StandardFamily:ISO-12945", "skipped", "Already exists."));
            }
            else
            {
                var created = await _catalog.CreateStandardFamilyAsync(
                    new OdmNxCreateStandardFamilyRequest(
                        "ISO-12945",
                        "Pilling Standard Family",
                        "Cycle 0 demo standard family",
                        "StandardFamily:ISO-12945@1.0.0",
                        "Active"),
                    ct);
                if (created.IsFailure)
                {
                    hasError = true;
                    steps.Add(new OdmNxDemoSeedStep("StandardFamily:ISO-12945", "error", created.Error));
                }
                else
                {
                    steps.Add(new OdmNxDemoSeedStep("StandardFamily:ISO-12945", "created"));
                    var contribution = await _catalog.SetStandardFamilyContributionAsync(
                        new OdmNxSetStandardFamilyContributionRequest(
                            "ISO-12945",
                            "PillingCycle",
                            IsDefaultProducer: true,
                            Priority: 10),
                        ct);
                    steps.Add(contribution.IsSuccess
                        ? new OdmNxDemoSeedStep("StandardFamily:ISO-12945:contribution:PillingCycle", "created")
                        : new OdmNxDemoSeedStep("StandardFamily:ISO-12945:contribution:PillingCycle", "error", contribution.Error));
                    hasError |= contribution.IsFailure;
                }
            }

            // 4. Standard（系统 ID + 人工标准代码）
            var standard = await _catalog.GetStandardAsync(DemoStandardId, ct);
            if (standard.IsSuccess)
            {
                steps.Add(new OdmNxDemoSeedStep($"Standard:{DemoStandardId}", "skipped", "Already exists."));
            }
            else
            {
                var created = await _catalog.CreateStandardAsync(
                    new OdmNxCreateStandardRequest(
                        DemoStandardId,
                        "Pilling method",
                        DemoStandardCode,
                        "ISO-12945",
                        "Cycle 0 demo standard",
                        null,
                        "Active"),
                    ct);
                if (created.IsFailure)
                {
                    hasError = true;
                    steps.Add(new OdmNxDemoSeedStep($"Standard:{DemoStandardId}", "error", created.Error));
                }
                else
                {
                    steps.Add(new OdmNxDemoSeedStep($"Standard:{DemoStandardId}", "created", DemoStandardCode));
                    var contribution = await _catalog.SetStandardContributionAsync(
                        new OdmNxSetStandardContributionRequest(
                            DemoStandardId,
                            "PillingCycle",
                            IsDefaultProducer: true,
                            Priority: 10),
                        ct);
                    steps.Add(contribution.IsSuccess
                        ? new OdmNxDemoSeedStep($"Standard:{DemoStandardId}:contribution:PillingCycle", "created")
                        : new OdmNxDemoSeedStep($"Standard:{DemoStandardId}:contribution:PillingCycle", "error", contribution.Error));
                    hasError |= contribution.IsFailure;
                }
            }

            // 5. Buyer + packages + lines
            var buyer = await _catalog.GetBuyerAsync("SFL_NGB_10001", ct);
            if (buyer.IsSuccess)
            {
                steps.Add(new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001", "skipped", "Already exists."));
            }
            else
            {
                var created = await _catalog.CreateBuyerAsync(
                    new OdmNxCreateBuyerRequest(
                        "SFL_NGB_10001",
                        "SFL Buyer",
                        "Cycle 0 demo buyer",
                        "Active"),
                    ct);
                if (created.IsFailure)
                {
                    hasError = true;
                    steps.Add(new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001", "error", created.Error));
                }
                else
                {
                    steps.Add(new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001", "created"));
                    hasError |= !await EnsureBuyerPackagesAsync(steps, ct);
                }
            }

            // 6. Rule DSL: 标准族通用规则 + 买家覆盖规则，各自 draft -> publish -> activate
            var standardPublication = await EnsureDemoRuleSetAsync(
                "StandardFamily",
                "ISO-12945",
                "RuleSet:ISO-12945",
                BuildPillingStandardFamilyDemoDsl,
                steps,
                ct);
            var buyerPublication = await EnsureDemoRuleSetAsync(
                "Buyer",
                "SFL_NGB_10001",
                "RuleSet:SFL_NGB_10001",
                BuildPillingBuyerOverrideDemoDsl,
                steps,
                ct);
            hasError |= standardPublication is null || buyerPublication is null;

            if (standardPublication is not null)
            {
                hasError |= !await EnsureStandardFamilyRuleSetRefAsync(
                    standardPublication.Value.Reference,
                    steps,
                    ct);
            }

            // 7. Demo binding + policy scaffolding（含买家 OverrideRuleSet manual policy）
            if (standardPublication is not null && buyerPublication is not null)
            {
                hasError |= !await EnsureDemoBindingAndPoliciesAsync(
                    standardPublication.Value.Id,
                    buyerPublication.Value.Reference,
                    steps,
                    ct);
            }

            var report = new OdmNxDemoSeedReport(
                !hasError,
                steps,
                standardPublication?.Reference,
                BuildSuggestedExchangeRequestJson());
            return OldShare.Result<OdmNxDemoSeedReport>.Ok(report);
        }

        private async Task<bool> EnsureStandardFamilyRuleSetRefAsync(
            string ruleSetReference,
            List<OdmNxDemoSeedStep> steps,
            CancellationToken ct)
        {
            var family = await _catalog.GetStandardFamilyAsync("ISO-12945", ct);
            if (family.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep("StandardFamily:ISO-12945:ruleset-ref", "error", family.Error));
                return false;
            }

            if (string.Equals(family.Value!.RuleSetRef, ruleSetReference, StringComparison.OrdinalIgnoreCase))
            {
                steps.Add(new OdmNxDemoSeedStep("StandardFamily:ISO-12945:ruleset-ref", "skipped", "Already up to date."));
                return true;
            }

            var updated = await _catalog.UpdateStandardFamilyAsync(
                new OdmNxUpdateStandardFamilyRequest(
                    family.Value.StandardFamilyId,
                    family.Value.Name,
                    family.Value.Description,
                    ruleSetReference,
                    family.Value.ProvidedCapabilities,
                    family.Value.SourcePriority),
                ct);
            steps.Add(updated.IsSuccess
                ? new OdmNxDemoSeedStep("StandardFamily:ISO-12945:ruleset-ref", "updated", ruleSetReference)
                : new OdmNxDemoSeedStep("StandardFamily:ISO-12945:ruleset-ref", "error", updated.Error));
            return updated.IsSuccess;
        }

        private async Task<bool> EnsureParamAsync(
            string name,
            string valueType,
            string displayName,
            string? unit,
            List<OdmNxDemoSeedStep> steps,
            CancellationToken ct)
        {
            var existing = await _catalog.GetParamDefinitionAsync(name, ct);
            if (existing.IsSuccess)
            {
                if (string.Equals(existing.Value!.Status, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    steps.Add(new OdmNxDemoSeedStep($"ParamDefinition:{name}", "skipped", "Already exists and active."));
                    return true;
                }

                var activated = await _catalog.ActivateParamDefinitionAsync(name, ct);
                steps.Add(activated.IsSuccess
                    ? new OdmNxDemoSeedStep($"ParamDefinition:{name}", "activated", "Existing definition activated.")
                    : new OdmNxDemoSeedStep($"ParamDefinition:{name}:activate", "error", activated.Error));
                return activated.IsSuccess;
            }

            var created = await _catalog.CreateParamDefinitionAsync(
                new OdmNxCreateParamDefinitionRequest(
                    name,
                    valueType,
                    displayName,
                    Unit: unit),
                ct);
            if (created.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep($"ParamDefinition:{name}", "error", created.Error));
                return false;
            }

            steps.Add(new OdmNxDemoSeedStep($"ParamDefinition:{name}", "created"));
            var activation = await _catalog.ActivateParamDefinitionAsync(name, ct);
            if (activation.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep($"ParamDefinition:{name}:activate", "error", activation.Error));
                return false;
            }

            return true;
        }

        private async Task<bool> EnsureGroupAndRequirementsAsync(List<OdmNxDemoSeedStep> steps, CancellationToken ct)
        {
            var ok = true;
            var group = await _catalog.AddRequirementGroupAsync(
                new OdmNxAddRequirementGroupRequest("PFO_008", "Base", "Base", "Result"),
                ct);
            steps.Add(group.IsSuccess
                ? new OdmNxDemoSeedStep("TestItem:PFO_008:group:Base", "created")
                : new OdmNxDemoSeedStep("TestItem:PFO_008:group:Base", "error", group.Error));
            ok &= group.IsSuccess;

            var pillingRequirement = await _catalog.SetTestItemRequirementAsync(
                new OdmNxSetTestItemRequirementRequest(
                    "PFO_008",
                    "Base",
                    "PillingCycle",
                    IsRequired: true,
                    MissingPolicy: "RequireInput"),
                ct);
            steps.Add(pillingRequirement.IsSuccess
                ? new OdmNxDemoSeedStep("TestItem:PFO_008:requirement:PillingCycle", "created")
                : new OdmNxDemoSeedStep("TestItem:PFO_008:requirement:PillingCycle", "error", pillingRequirement.Error));
            ok &= pillingRequirement.IsSuccess;

            var modeRequirement = await _catalog.SetTestItemRequirementAsync(
                new OdmNxSetTestItemRequirementRequest(
                    "PFO_008",
                    "Base",
                    "Mode",
                    IsRequired: true,
                    MissingPolicy: "UseDefault",
                    DefaultValue: "Original-Sample Mode"),
                ct);
            steps.Add(modeRequirement.IsSuccess
                ? new OdmNxDemoSeedStep("TestItem:PFO_008:requirement:Mode", "created")
                : new OdmNxDemoSeedStep("TestItem:PFO_008:requirement:Mode", "error", modeRequirement.Error));
            ok &= modeRequirement.IsSuccess;
            return ok;
        }

        private async Task<bool> EnsureBuyerPackagesAsync(List<OdmNxDemoSeedStep> steps, CancellationToken ct)
        {
            var ok = true;
            foreach (var package in new[]
                     {
                         (PackageId: "PKG-WOVEN", MenuName: "Woven Package", Code: "W", LineId: "L-W"),
                         (PackageId: "PKG-KNIT", MenuName: "Knit Package", Code: "K", LineId: "L-K")
                     })
            {
                var addPackage = await _catalog.AddBuyerPackageAsync(
                    new OdmNxAddBuyerPackageRequest(
                        "SFL_NGB_10001",
                        package.PackageId,
                        package.MenuName,
                        package.Code,
                        "1.0",
                        "Active"),
                    ct);
                steps.Add(addPackage.IsSuccess
                    ? new OdmNxDemoSeedStep($"Buyer:SFL_NGB_10001:package:{package.PackageId}", "created")
                    : new OdmNxDemoSeedStep($"Buyer:SFL_NGB_10001:package:{package.PackageId}", "error", addPackage.Error));
                ok &= addPackage.IsSuccess;

                var addLine = await _catalog.AddPackageLineAsync(
                    new OdmNxAddPackageLineRequest(
                        "SFL_NGB_10001",
                        package.PackageId,
                        package.LineId,
                        TestItemId: "PFO_008",
                        Priority: 10),
                    ct);
                steps.Add(addLine.IsSuccess
                    ? new OdmNxDemoSeedStep($"Buyer:SFL_NGB_10001:package:{package.PackageId}:line:{package.LineId}", "created")
                    : new OdmNxDemoSeedStep($"Buyer:SFL_NGB_10001:package:{package.PackageId}:line:{package.LineId}", "error", addLine.Error));
                ok &= addLine.IsSuccess;
            }

            return ok;
        }

        private async Task<(string Reference, Guid Id)?> EnsureDemoRuleSetAsync(
            string scopeType,
            string scopeKey,
            string stepKey,
            Func<string, string> buildDsl,
            List<OdmNxDemoSeedStep> steps,
            CancellationToken ct)
        {
            var listed = await _rules.ListPublicationsAsync(scopeType, scopeKey, null, ct);
            if (listed.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep(stepKey, "error", listed.Error));
                return null;
            }

            var publications = listed.Value!
                .OrderBy(item => item.Version, StringComparer.OrdinalIgnoreCase)
                .ToList();

            OdmNxRulePublicationView? existing = null;
            foreach (var publication in publications.Where(item =>
                         !string.Equals(item.Status, "Archived", StringComparison.OrdinalIgnoreCase)))
            {
                var edit = await _rules.GetForEditAsync(publication.Id, ct);
                if (edit.IsSuccess &&
                    string.Equals(edit.Value!.Format, "Dsl", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(
                        NormalizeSource(edit.Value.SourceText),
                        NormalizeSource(buildDsl(publication.Version)),
                        StringComparison.Ordinal))
                {
                    existing = publication;
                    break;
                }
            }

            if (existing is null)
            {
                var version = NextDemoVersion(publications.Select(item => item.Version));
                var draft = await _rules.CreateDraftAsync(
                    new OdmNxCreateRuleDraftRequest(
                        scopeType,
                        scopeKey,
                        version,
                        "1.0",
                        "Dsl",
                        buildDsl(version)),
                    ct);
                if (draft.IsFailure)
                {
                    steps.Add(new OdmNxDemoSeedStep(stepKey, "error", draft.Error));
                    return null;
                }

                existing = draft.Value!.Publication;
                steps.Add(new OdmNxDemoSeedStep(stepKey, "draft-created", existing.Reference));
            }
            else
            {
                steps.Add(new OdmNxDemoSeedStep(stepKey, "found", existing.Reference));
            }

            if (string.Equals(existing.Status, "Draft", StringComparison.OrdinalIgnoreCase))
            {
                var published = await _rules.PublishAsync(existing.Id, "demo-seed", ct);
                if (published.IsFailure)
                {
                    steps.Add(new OdmNxDemoSeedStep($"{stepKey}:publish", "error", published.Error));
                    return null;
                }

                existing = published.Value!;
                steps.Add(new OdmNxDemoSeedStep($"{stepKey}:publish", "published"));
            }

            if (string.Equals(existing.Status, "Published", StringComparison.OrdinalIgnoreCase))
            {
                var activated = await _rules.ActivateAsync(existing.Id, "demo-seed", ct);
                if (activated.IsFailure)
                {
                    steps.Add(new OdmNxDemoSeedStep($"{stepKey}:activate", "error", activated.Error));
                    return null;
                }

                existing = activated.Value!;
                steps.Add(new OdmNxDemoSeedStep($"{stepKey}:activate", "activated"));
            }

            if (!string.Equals(existing.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                steps.Add(new OdmNxDemoSeedStep(stepKey, "error", $"Unexpected publication status '{existing.Status}'."));
                return null;
            }

            steps.Add(new OdmNxDemoSeedStep(stepKey, "active", existing.Reference));
            return (existing.Reference, existing.Id);
        }

        private static string NormalizeSource(string? sourceText)
            => (sourceText ?? string.Empty).Replace("\r\n", "\n").Trim();

        private static string NextDemoVersion(IEnumerable<string> versions)
        {
            var parsed = new List<(int Major, int Minor, int Patch)>();
            foreach (var version in versions)
            {
                var parts = (version ?? string.Empty).Split('.');
                if (parts.Length >= 3 &&
                    int.TryParse(parts[0], out var major) &&
                    int.TryParse(parts[1], out var minor) &&
                    int.TryParse(parts[2], out var patch))
                {
                    parsed.Add((major, minor, patch));
                }
            }

            if (parsed.Count == 0)
                return "1.0.0";

            var max = parsed.OrderByDescending(v => v.Major).ThenByDescending(v => v.Minor).ThenByDescending(v => v.Patch).First();
            return $"{max.Major}.{max.Minor}.{max.Patch + 1}";
        }

        private async Task<bool> EnsureDemoBindingAndPoliciesAsync(
            Guid publicationId,
            string buyerRuleSetReference,
            List<OdmNxDemoSeedStep> steps,
            CancellationToken ct)
        {
            var ok = true;

            // 买家覆盖 ManualPolicy：SFL_NGB_10001 的 OverrideRuleSet 引用 Buyer:SFL_NGB_10001@1.0.0。
            var buyer = await _catalog.GetBuyerAsync("SFL_NGB_10001", ct);
            if (buyer.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001:manual-policy", "error", buyer.Error));
                ok = false;
            }
            else if (buyer.Value!.ManualPolicies.Any(item =>
                         string.Equals(item.PolicyKey, "PillingCyclePolicy", StringComparison.OrdinalIgnoreCase)))
            {
                steps.Add(new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001:manual-policy", "skipped", "Already exists."));
            }
            else
            {
                var created = await _catalog.AddBuyerManualPolicyAsync(
                    new OdmNxAddBuyerManualPolicyRequest(
                        "SFL_NGB_10001",
                        "PillingCyclePolicy",
                        "OverrideRuleSet",
                        buyerRuleSetReference,
                        "PFO_008",
                        new[] { "PillingCycle" },
                        IsEnabled: true),
                    ct);
                steps.Add(created.IsSuccess
                    ? new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001:manual-policy", "created", buyerRuleSetReference)
                    : new OdmNxDemoSeedStep("Buyer:SFL_NGB_10001:manual-policy", "error", created.Error));
                ok &= created.IsSuccess;
            }

            // 绑定：PFO_008 × 标准（Active；无 supplement 规则集，不改变主演示结果）。
            var bindings = await _policies.ListBindingsByTestItemAsync("PFO_008", ct);
            if (bindings.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep($"Binding:PFO_008:{DemoStandardId}", "error", bindings.Error));
                ok = false;
            }
            else
            {
                var existingBinding = bindings.Value!.FirstOrDefault(item =>
                    string.Equals(item.StandardId, DemoStandardId, StringComparison.OrdinalIgnoreCase));
                if (existingBinding is not null)
                {
                    steps.Add(new OdmNxDemoSeedStep(
                        $"Binding:PFO_008:{DemoStandardId}",
                        "skipped",
                        $"Already exists: {existingBinding.Id}."));
                }
                else
                {
                    var created = await _policies.CreateBindingAsync(
                        new OdmNxCreateBindingRequest(
                            "PFO_008",
                            StandardId: DemoStandardId,
                            SupplementRuleSetRef: null,
                            ProducerPreference: null,
                            Priority: 10,
                            Status: "Active"),
                        ct);
                    steps.Add(created.IsSuccess
                        ? new OdmNxDemoSeedStep($"Binding:PFO_008:{DemoStandardId}", "created", created.Value!.Id.ToString())
                        : new OdmNxDemoSeedStep($"Binding:PFO_008:{DemoStandardId}", "error", created.Error));
                    ok &= created.IsSuccess;
                }
            }

            // 需求策略（Draft，不自动参与控制层；用于演示策略配置列表）。
            var requirementPolicies = await _policies.ListRequirementPoliciesAsync("TestItem", "PFO_008", ct);
            if (requirementPolicies.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep("RequirementPolicy:PFO_008-control", "error", requirementPolicies.Error));
                ok = false;
            }
            else if (requirementPolicies.Value!.Any(item =>
                         string.Equals(item.PolicyKey, "PFO_008-control", StringComparison.OrdinalIgnoreCase)))
            {
                steps.Add(new OdmNxDemoSeedStep("RequirementPolicy:PFO_008-control", "skipped", "Already exists."));
            }
            else
            {
                var created = await _policies.CreateRequirementPolicyAsync(
                    new OdmNxCreateRequirementPolicyRequest(
                        "PFO_008-control",
                        "TestItem",
                        "PFO_008",
                        publicationId,
                        IsEnabled: true),
                    ct);
                steps.Add(created.IsSuccess
                    ? new OdmNxDemoSeedStep("RequirementPolicy:PFO_008-control", "created", "Draft")
                    : new OdmNxDemoSeedStep("RequirementPolicy:PFO_008-control", "error", created.Error));
                ok &= created.IsSuccess;
            }

            // 适用性策略（Draft；条件永不命中，不改变主演示结果）。
            var applicabilityPolicies = await _policies.ListApplicabilityPoliciesAsync("Global", null, ct);
            if (applicabilityPolicies.IsFailure)
            {
                steps.Add(new OdmNxDemoSeedStep("ApplicabilityPolicy:PFO_008-demo-noop", "error", applicabilityPolicies.Error));
                ok = false;
            }
            else if (applicabilityPolicies.Value!.Any(item =>
                         string.Equals(item.PolicyKey, "PFO_008-demo-noop", StringComparison.OrdinalIgnoreCase)))
            {
                steps.Add(new OdmNxDemoSeedStep("ApplicabilityPolicy:PFO_008-demo-noop", "skipped", "Already exists."));
            }
            else
            {
                const string neverMatchConditionJson =
                    """{"$type":"comparison","left":{"$type":"field","path":"BuyerCode"},"operator":"Equal","right":{"$type":"literal","value":"DEMO_NEVER_MATCH"}}""";
                var created = await _policies.CreateApplicabilityPolicyAsync(
                    new OdmNxCreateApplicabilityPolicyRequest(
                        "PFO_008-demo-noop",
                        "Global",
                        null,
                        "Parameter",
                        "PillingCycle",
                        neverMatchConditionJson,
                        "NotApplicable",
                        "DEMO_NEVER_MATCH",
                        "Demo policy (Draft, never matches)."),
                    ct);
                steps.Add(created.IsSuccess
                    ? new OdmNxDemoSeedStep("ApplicabilityPolicy:PFO_008-demo-noop", "created", "Draft")
                    : new OdmNxDemoSeedStep("ApplicabilityPolicy:PFO_008-demo-noop", "error", created.Error));
                ok &= created.IsSuccess;
            }

            return ok;
        }

        private static string BuildSuggestedExchangeRequestJson()
        {
            var request = new
            {
                contractVersion = "1.0",
                testItemId = "PFO_008",
                standardIds = new[] { DemoStandardId },
                buyerId = "SFL_NGB_10001",
                packageSelections = new[] { new { packageId = "PKG-WOVEN", lineId = "L-W" } },
                inputs = new Dictionary<string, object?>
                {
                    ["BuyerCode"] = "SFL_NGB_10001",
                    ["FiberContent"] = new[]
                    {
                        new Dictionary<string, object?>
                        {
                            ["Name"] = "Polyester",
                            ["Category"] = "Synthetic",
                            ["Percent"] = 100
                        }
                    }
                },
                traceLevel = "Rules",
                externalReference = "DEMO-PFO-008-WOVEN"
            };
            return JsonSerializer.Serialize(request, new JsonSerializerOptions
            {
                WriteIndented = true
            });
        }

        private static string BuildPillingStandardFamilyDemoDsl(string version)
            => PillingStandardFamilyDemoDslTemplate.Replace("__VERSION__", version);

        private const string PillingStandardFamilyDemoDslTemplate = """
ruleset version "__VERSION__" schemaVersion "1.0"

rule R-PILLING-WOVEN-2000 priority 10 stopOnMatch true
when Manual.SelectedPackage.MenuName == "Woven Package"
then {
  PillingCycle = 2000
}

rule R-PILLING-PLANT-MAJORITY-14400 priority 20 stopOnMatch true
when Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    plantPct > 0 and plantPct >= animalPct and plantPct >= syntheticPct
  )
then {
  PillingCycle = 14400
}

rule R-PILLING-ANIMAL-MAJORITY-7200 priority 30 stopOnMatch true
when Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    animalPct > 0 and animalPct >= plantPct and animalPct >= syntheticPct
  )
then {
  PillingCycle = 7200
}

rule R-PILLING-SYNTHETIC-MAJORITY-10800 priority 40 stopOnMatch true
when Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    syntheticPct > 0 and syntheticPct >= plantPct and syntheticPct >= animalPct
  )
then {
  PillingCycle = 10800
}
""";

        private static string BuildPillingBuyerOverrideDemoDsl(string version)
            => PillingBuyerOverrideDemoDslTemplate.Replace("__VERSION__", version);

        private const string PillingBuyerOverrideDemoDslTemplate = """
ruleset version "__VERSION__" schemaVersion "1.0"

rule R-BUYER-SFL-WOVEN-2000 priority 10 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName == "Woven Package"
then {
  PillingCycle = 2000
}
""";
    }
}

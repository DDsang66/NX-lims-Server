using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Repositories;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

/// <summary>
/// P8-10 中性配置导入服务：dry-run、幂等 apply、严格 ID 规范化、规则集校验与失败不落库。
/// </summary>
public sealed class ConfigurationImportServiceTests
{
    private const string SystemBuyer = "SFL_NGB_10001";
    private const string PillingFamilyId = "ISO-12945";
    private const string PillingStandardId = "ISO-12945-1";
    private const string PillingTestItemId = "PFO_008";
    private const string PackageId = "PKG-1";
    private const string LineId = "L-1";

    [Fact]
    public async Task DryRunAndApply_ImportsCoreConfigurationAndIsIdempotent()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var request = BuildCompleteRequest();

        var dryRun = await env.Service.DryRunAsync(request);
        Assert.True(dryRun.IsSuccess, dryRun.Error?.Message);
        Assert.True(dryRun.Value!.DryRun);
        Assert.True(
            dryRun.Value.CanApply,
            string.Join("; ", dryRun.Value.Issues.Select(issue => issue.Code + ":" + issue.Message)));
        Assert.Equal(0, dryRun.Value.AppliedCount);
        Assert.Equal(7, dryRun.Value.PlannedCount);
        Assert.Equal(0, dryRun.Value.ErrorCount);
        Assert.All(dryRun.Value.Items, item => Assert.Equal(ConfigurationImportItemStatus.Planned, item.Status));

        Assert.Null(await env.ParamDefinitions.GetByNameAsync("PillingCycle"));
        Assert.Null(await env.TestItems.GetByIdAsync(TestItemId.Create(PillingTestItemId)));

        var applied = await env.Service.ApplyAsync(request);
        Assert.True(applied.IsSuccess, applied.Error?.Message);
        Assert.False(applied.Value!.DryRun);
        Assert.True(applied.Value.CanApply);
        Assert.Equal(7, applied.Value.AppliedCount);
        Assert.Equal(0, applied.Value.ErrorCount);
        Assert.All(applied.Value.Items, item => Assert.Equal(ConfigurationImportItemStatus.Applied, item.Status));

        var pillingCycleDefinition = await env.ParamDefinitions.GetByNameAsync("PillingCycle");
        Assert.NotNull(pillingCycleDefinition);
        Assert.Equal(ParamDefinitionStatus.Active, pillingCycleDefinition!.Status);
        Assert.Equal(ParamValueType.Number, pillingCycleDefinition.ValueType);

        var testItem = await env.TestItems.GetByIdAsync(TestItemId.Create(PillingTestItemId));
        Assert.NotNull(testItem);
        var baseGroup = Assert.Single(testItem!.RequirementGroups);
        Assert.Equal("Base", baseGroup.GroupKey);
        Assert.Contains(baseGroup.Requirements, requirement =>
            requirement.ParamName == "PillingCycle" &&
            requirement.MissingPolicy == RequirementMissingPolicy.RequireInput);
        Assert.Contains(baseGroup.Requirements, requirement =>
            requirement.ParamName == "Mode" &&
            requirement.MissingPolicy == RequirementMissingPolicy.UseDefault &&
            Equals(requirement.DefaultValue, "Original-Sample Mode"));

        var family = await env.StandardFamilies.GetByIdAsync(StandardFamilyId.Create(PillingFamilyId));
        Assert.NotNull(family);
        Assert.Equal(ScopeStatus.Active, family!.Status);
        Assert.NotNull(family.RuleSetRef);
        Assert.Contains(family.ProvidedParameters, contribution => contribution.ParamName == "PillingCycle");

        var standard = await env.Standards.GetByIdAsync(StandardId.Create(PillingStandardId));
        Assert.NotNull(standard);
        Assert.Equal("ISO-12945", standard!.FamilyId?.Value);

        var buyer = await env.Buyers.GetByIdAsync(BuyerId.Create(SystemBuyer));
        Assert.NotNull(buyer);
        var package = Assert.Single(buyer!.Packages);
        Assert.Equal(PackageId, package.PackageId.Value);
        var line = Assert.Single(package.Lines);
        Assert.Equal(PillingTestItemId, line.TestItemId?.Value);
        Assert.Equal("StandardFamily:ISO-12945@1.0.0", line.RuleSetRef);

        var publication = await env.Publications.GetByReferenceAsync("StandardFamily:ISO-12945@1.0.0");
        Assert.NotNull(publication);
        Assert.Equal(RuleSetPublicationStatus.Active, publication!.Status);
        Assert.Equal(family.RuleSetRef, publication.Reference);

        Assert.Equal(2, (await env.ParamDefinitions.ListAsync()).Count);
        Assert.Single(await env.TestItems.ListAsync());
        Assert.Single(await env.StandardFamilies.ListAsync());
        Assert.Single(await env.Standards.ListAsync());
        Assert.Single(await env.Buyers.ListAsync());
        var listedPublications = await env.Publications.ListAsync(
            RuleSetScopeType.StandardFamily,
            PillingFamilyId,
            RuleSetPublicationStatus.Active);
        Assert.Single(listedPublications);

        var rerun = await env.Service.ApplyAsync(request);
        Assert.True(rerun.IsSuccess, rerun.Error?.Message);
        Assert.Equal(0, rerun.Value!.AppliedCount);
        Assert.Equal(7, rerun.Value.SkippedCount);
        Assert.All(rerun.Value.Items, item => Assert.Equal(ConfigurationImportItemStatus.SkippedExisting, item.Status));
    }

    [Fact]
    public async Task DuplicateKeysAfterNormalizationAreRejectedWithoutWriting()
    {
        await using var env = await TestEnvironment.CreateAsync();

        var request = new ConfigurationImportRequest
        {
            ParamDefinitions = new[]
            {
                new ImportParamDefinition("ParamA", ParamValueType.String, "Param A"),
                new ImportParamDefinition(" parama ", ParamValueType.Number, "Param A duplicate")
            }
        };

        var report = await env.Service.ApplyAsync(request);
        Assert.True(report.IsSuccess, report.Error?.Message);
        Assert.False(report.Value!.CanApply);
        Assert.Equal(0, report.Value.AppliedCount);
        Assert.Equal(1, report.Value.ErrorCount);
        Assert.Contains(report.Value.Issues, issue => issue.Code == ConfigurationImportIssueCodes.DuplicateKey);
        Assert.Null(await env.ParamDefinitions.GetByNameAsync("ParamA"));
    }

    [Fact]
    public async Task InvalidEntitiesAndRuleSetsAreReportedAndPreventAnyWrite()
    {
        await using var env = await TestEnvironment.CreateAsync();

        var tooLongId = new string('X', TestItemId.MaxLength + 1);
        var request = new ConfigurationImportRequest
        {
            ParamDefinitions = new[]
            {
                new ImportParamDefinition("ValidParam", ParamValueType.String, "Valid Param")
            },
            TestItems = new[]
            {
                new ImportTestItem(tooLongId, "Too Long", "过长", null, TestGroup.Physics)
            },
            RuleSetPublications = new[]
            {
                new ImportRuleSetPublication(
                    RuleSetScopeType.StandardFamily,
                    PillingFamilyId,
                    "1.0.0",
                    "1.0",
                    "{\"version\":\"1.0.0\",\"schemaVersion\":\"1.0\",\"rules\":[{\"ruleId\":\"R-BAD\"}]}")
            }
        };

        var report = await env.Service.ApplyAsync(request);
        Assert.True(report.IsSuccess, report.Error?.Message);
        Assert.False(report.Value!.CanApply);
        Assert.Equal(0, report.Value.AppliedCount);
        Assert.Contains(report.Value.Issues, issue => issue.Code == ConfigurationImportIssueCodes.InvalidEntity);
        Assert.Contains(report.Value.Issues, issue => issue.Code == ConfigurationImportIssueCodes.InvalidRuleSet);

        Assert.Null(await env.ParamDefinitions.GetByNameAsync("ValidParam"));
        Assert.Null(await env.TestItems.GetByIdAsync(TestItemId.Create(PillingTestItemId)));
    }

    [Fact]
    public async Task MissingStandardFamilyReferenceAndPublicationContentConflictAreReported()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var baseRequest = BuildCompleteRequest();
        var initial = await env.Service.ApplyAsync(baseRequest);
        Assert.True(initial.IsSuccess, initial.Error?.Message);
        Assert.True(initial.Value!.CanApply);

        var missingFamilyRequest = new ConfigurationImportRequest
        {
            Standards = new[]
            {
                new ImportStandard("STANDARD-NO-FAMILY", "No family", FamilyId: "UNKNOWN-FAMILY")
            }
        };
        var missingFamily = await env.Service.DryRunAsync(missingFamilyRequest);
        Assert.True(missingFamily.IsSuccess, missingFamily.Error?.Message);
        Assert.False(missingFamily.Value!.CanApply);
        Assert.Contains(missingFamily.Value.Issues, issue => issue.Code == ConfigurationImportIssueCodes.MissingReference);

        var conflictingPublication = baseRequest with
        {
            RuleSetPublications = new[]
            {
                new ImportRuleSetPublication(
                    RuleSetScopeType.StandardFamily,
                    PillingFamilyId,
                    "1.0.0",
                    "1.0",
                    RuleSetJson("1.0.0", 14400))
            }
        };
        var conflict = await env.Service.DryRunAsync(conflictingPublication);
        Assert.True(conflict.IsSuccess, conflict.Error?.Message);
        Assert.False(conflict.Value!.CanApply);
        Assert.Contains(conflict.Value.Issues, issue => issue.Code == ConfigurationImportIssueCodes.ReferenceConflict);
    }

    private static ConfigurationImportRequest BuildCompleteRequest()
    {
        var publicationJson = RuleSetJson("1.0.0", 2000);
        return new ConfigurationImportRequest
        {
            ParamDefinitions = new[]
            {
                new ImportParamDefinition(
                    "PillingCycle",
                    ParamValueType.Number,
                    "Pilling Cycle",
                    Unit: "revs"),
                new ImportParamDefinition(
                    "Mode",
                    ParamValueType.String,
                    "Mode")
            },
            TestItems = new[]
            {
                new ImportTestItem(
                    PillingTestItemId,
                    "Pilling Resistance",
                    "织物起球",
                    null,
                    TestGroup.Physics,
                    Status: TestItemStatus.Active,
                    RequirementGroups: new[]
                    {
                        new ImportRequirementGroup(
                            "Base",
                            Requirements: new[]
                            {
                                new ImportTestItemRequirement(
                                    "PillingCycle",
                                    IsRequired: true,
                                    RequirementMissingPolicy.RequireInput),
                                new ImportTestItemRequirement(
                                    "Mode",
                                    IsRequired: true,
                                    RequirementMissingPolicy.UseDefault,
                                    DefaultValue: "Original-Sample Mode")
                            })
                    })
            },
            StandardFamilies = new[]
            {
                new ImportStandardFamily(
                    PillingFamilyId,
                    "Pilling Standard Family",
                    Status: ScopeStatus.Active,
                    RuleSetRef: "StandardFamily:ISO-12945@1.0.0",
                    Contributions: new[]
                    {
                        new ImportParameterContribution(
                            "PillingCycle",
                            IsDefaultProducer: true,
                            Priority: 10)
                    })
            },
            Standards = new[]
            {
                new ImportStandard(
                    PillingStandardId,
                    "Pilling method",
                    FamilyId: PillingFamilyId,
                    Status: ScopeStatus.Active,
                    Contributions: new[]
                    {
                        new ImportParameterContribution(
                            "PillingCycle",
                            IsDefaultProducer: true,
                            Priority: 10)
                    })
            },
            Buyers = new[]
            {
                new ImportBuyer(
                    SystemBuyer,
                    "SFL Buyer",
                    Status: ScopeStatus.Active,
                    Packages: new[]
                    {
                        new ImportBuyerPackage(
                            PackageId,
                            MenuName: "Knit Package",
                            PackageCode: "K",
                            Version: "1.0",
                            Status: ScopeStatus.Active,
                            Lines: new[]
                            {
                                new ImportPackageLine(
                                    LineId,
                                    TestItemId: PillingTestItemId,
                                    RuleSetRef: "StandardFamily:ISO-12945@1.0.0",
                                    Priority: 10)
                            })
                    })
            },
            RuleSetPublications = new[]
            {
                new ImportRuleSetPublication(
                    RuleSetScopeType.StandardFamily,
                    PillingFamilyId,
                    "1.0.0",
                    "1.0",
                    publicationJson)
            }
        };
    }

    private static string RuleSetJson(string version, long pillingCycle)
    {
        var action =
            "{\"targetParameter\":\"PillingCycle\",\"value\":{\"$type\":\"literal\",\"value\":" +
            pillingCycle +
            "}}";
        return "{\"version\":\"" + version + "\",\"schemaVersion\":\"1.0\",\"rules\":[" +
               "{\"ruleId\":\"R-PILLING\",\"priority\":10,\"isActive\":true,\"stopOnMatch\":true," +
               "\"condition\":{\"$type\":\"comparison\",\"left\":{\"$type\":\"field\",\"path\":\"BuyerCode\"},\"operator\":\"Equal\",\"right\":{\"$type\":\"literal\",\"value\":\"SFL_NGB_10001\"}}," +
               "\"actions\":[" + action + "]}" +
               "]}";
    }

    private sealed class TestEnvironment : IAsyncDisposable
    {
        private TestEnvironment(
            HostDbContext context,
            ParamDefinitionRepository paramDefinitions,
            TestItemRepository testItems,
            StandardFamilyRepository standardFamilies,
            StandardRepository standards,
            BuyerRepository buyers,
            RuleSetPublicationRepository publications,
            ConfigurationImportService service)
        {
            Context = context;
            ParamDefinitions = paramDefinitions;
            TestItems = testItems;
            StandardFamilies = standardFamilies;
            Standards = standards;
            Buyers = buyers;
            Publications = publications;
            Service = service;
        }

        public HostDbContext Context { get; }
        public ParamDefinitionRepository ParamDefinitions { get; }
        public TestItemRepository TestItems { get; }
        public StandardFamilyRepository StandardFamilies { get; }
        public StandardRepository Standards { get; }
        public BuyerRepository Buyers { get; }
        public RuleSetPublicationRepository Publications { get; }
        public ConfigurationImportService Service { get; }

        public static Task<TestEnvironment> CreateAsync()
        {
            var options = new DbContextOptionsBuilder<HostDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;
            var clock = new MutableClock(new DateTime(2026, 12, 26, 9, 0, 0, DateTimeKind.Utc));
            var context = new HostDbContext(options, clock);
            var paramDefinitions = new ParamDefinitionRepository(context);
            var testItems = new TestItemRepository(context);
            var standardFamilies = new StandardFamilyRepository(context);
            var standards = new StandardRepository(context);
            var buyers = new BuyerRepository(context);
            var publications = new RuleSetPublicationRepository(context);
            var service = new ConfigurationImportService(
                paramDefinitions,
                testItems,
                standardFamilies,
                standards,
                buyers,
                publications,
                new HostUnitOfWork(context),
                clock);
            return Task.FromResult(new TestEnvironment(
                context,
                paramDefinitions,
                testItems,
                standardFamilies,
                standards,
                buyers,
                publications,
                service));
        }

        public ValueTask DisposeAsync() => Context.DisposeAsync();
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}

using Microsoft.EntityFrameworkCore;
using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Application.Services;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Preview;
using OdmNx.Host.Domain.Aggregates.Authoring;
using OdmNx.Host.Domain.Aggregates.ParamDefinitions;
using OdmNx.Host.Domain.Aggregates.Publications;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.ValueObjects;
using OdmNx.Host.Infrastructure.Persistence;
using OdmNx.Host.Infrastructure.Providers;
using OdmNx.Host.Infrastructure.Repositories;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class RuleAuthoringPersistenceTests
{
    private const string SampleDsl = """
    ruleset version "1.0.0" schemaVersion "1.0"

    rule R-PREWASH-001 priority 10
    when NeedWash == true and FabricStructure != "Knitted"
    then {
      RequirementMode = "Washed"
      WashCycles = 5
    }

    rule R-PILLING-001 priority 20
    when exists(TierCode) and TierCode in ["A", "B"]
    then {
      PillingGradeOriginal = switch TierCode {
        "A" => "Alpha"
        "B" => "Beta"
        else => "Other"
      }
    }
    """;

    /// <summary>
    /// 验证 Authoring 草稿链路：预览不落库、创建草稿保存源文档、回显编辑、
    /// 更新源重新编译、发布后与运行时一致、已发布快照拒绝更新。
    /// </summary>
    [Fact]
    public async Task AuthoringFlow_CreatesEditsPreviewsPublishesAndMatchesRuntime()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 19, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var publications = new RuleSetPublicationRepository(context);
        var documents = new RuleSetAuthoringDocumentRepository(context);
        var paramDefinitions = new ParamDefinitionRepository(context);
        var unitOfWork = new HostUnitOfWork(context);
        await AddActiveParamDefinitionAsync(paramDefinitions, "RequirementMode", ParamValueType.String);
        await AddActiveParamDefinitionAsync(paramDefinitions, "WashCycles", ParamValueType.Number);
        await AddActiveParamDefinitionAsync(paramDefinitions, "PillingGradeOriginal", ParamValueType.String);
        await context.SaveChangesAsync();
        var compiler = new RuleAuthoringCompiler();
        var previewRunner = new RuleAuthoringPreviewRunner(compiler);
        var service = new RuleAuthoringApplicationService(
            publications,
            documents,
            compiler,
            previewRunner,
            paramDefinitions,
            unitOfWork);

        var previewConditions = new Dictionary<string, object?>
        {
            ["NeedWash"] = true,
            ["FabricStructure"] = "Woven",
            ["TierCode"] = "A"
        };

        var preview = await service.PreviewAsync(new PreviewRuleAuthoringCommand(
            AuthoringSourceFormat.Dsl,
            SampleDsl,
            Conditions: previewConditions));
        Assert.True(preview.IsSuccess, preview.Error?.Message);
        Assert.True(preview.Value!.IsValid, string.Join("; ", preview.Value.Diagnostics.Select(d => d.Message)));
        Assert.Equal("Washed", preview.Value.Parameters["RequirementMode"]);
        Assert.Equal(5L, Convert.ToInt64(preview.Value.Parameters["WashCycles"]));
        Assert.Equal("Alpha", preview.Value.Parameters["PillingGradeOriginal"]);
        Assert.Equal(0, context.Set<RuleSetPublication>().Count());
        Assert.Equal(0, context.Set<RuleSetAuthoringDocument>().Count());

        var created = await service.CreateDraftAsync(new CreateRuleAuthoringDraftCommand(
            RuleSetScopeType.TestItem,
            "DIM_001",
            "1.0.0",
            "1.0",
            AuthoringSourceFormat.Dsl,
            SampleDsl));
        Assert.True(created.IsSuccess, created.Error?.Message);
        var draft = created.Value!;
        Assert.Equal(RuleSetPublicationStatus.Draft, draft.Publication.Status);
        Assert.Equal("TestItem:DIM_001@1.0.0", draft.Publication.Reference);
        Assert.Equal(AuthoringSourceFormat.Dsl, draft.Source.Format);
        Assert.Equal(SampleDsl, draft.Source.SourceText);
        Assert.NotEmpty(draft.Descriptions);
        var originalHash = draft.Publication.ContentHash;

        var edit = await service.GetForEditAsync(draft.Publication.Id);
        Assert.True(edit.IsSuccess, edit.Error?.Message);
        Assert.Equal(SampleDsl, edit.Value!.Source.SourceText);
        Assert.Equal(AuthoringSourceFormat.Dsl, edit.Value.Source.Format);

        var updatedDsl = SampleDsl.Replace("WashCycles = 5", "WashCycles = 6");
        var updated = await service.UpdateSourceAsync(new UpdateRuleAuthoringSourceCommand(
            draft.Publication.Id,
            AuthoringSourceFormat.Dsl,
            updatedDsl));
        Assert.True(updated.IsSuccess, updated.Error?.Message);
        Assert.NotEqual(originalHash, updated.Value!.Publication.ContentHash);
        Assert.Equal(updatedDsl, updated.Value.Source.SourceText);

        var storedPublication = await publications.GetByIdAsync(draft.Publication.Id);
        Assert.NotNull(storedPublication);
        Assert.Contains("\"value\":6", storedPublication!.RuleSetJson);
        var storedDocument = await documents.GetByPublicationIdAsync(draft.Publication.Id);
        Assert.NotNull(storedDocument);
        Assert.Equal(updatedDsl, storedDocument!.SourceText);

        var publicationService = new RuleSetPublicationService(publications, clock, unitOfWork);
        var published = await publicationService.PublishAsync(
            new RuleSetPublicationActionCommand(draft.Publication.Id, "author"));
        Assert.True(published.IsSuccess, published.Error?.Message);
        var activated = await publicationService.ActivateAsync(
            new RuleSetPublicationActionCommand(draft.Publication.Id, "author"));
        Assert.True(activated.IsSuccess, activated.Error?.Message);
        Assert.Equal(RuleSetPublicationStatus.Active, activated.Value!.Status);

        var provider = new ScopedRuleSetProvider(publications);
        var runtime = new ParamEngineRuntime(provider, new ConditionEvaluator());
        var runtimeResult = await runtime.EvaluateAsync(new ParamEvaluationRequest
        {
            RuleSetVersion = draft.Publication.Reference,
            Conditions = previewConditions,
            TraceLevel = EvaluationTraceLevel.Rules
        });
        Assert.Equal("Washed", runtimeResult.Parameters["RequirementMode"]);
        Assert.Equal(6L, Convert.ToInt64(runtimeResult.Parameters["WashCycles"]));
        Assert.Equal("Alpha", runtimeResult.Parameters["PillingGradeOriginal"]);

        var immutable = await service.UpdateSourceAsync(new UpdateRuleAuthoringSourceCommand(
            draft.Publication.Id,
            AuthoringSourceFormat.Dsl,
            SampleDsl));
        Assert.True(immutable.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, immutable.Error!.Code);
        Assert.Contains("RULESET_NOT_DRAFT", immutable.Error.Details);
    }

    /// <summary>验证编译失败时不写入/不更新草稿，并返回可读诊断。</summary>
    [Fact]
    public async Task AuthoringFlow_InvalidSourceDoesNotPersist()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 20, 0, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var publications = new RuleSetPublicationRepository(context);
        var documents = new RuleSetAuthoringDocumentRepository(context);
        var paramDefinitions = new ParamDefinitionRepository(context);
        var compiler = new RuleAuthoringCompiler();
        var service = new RuleAuthoringApplicationService(
            publications,
            documents,
            compiler,
            new RuleAuthoringPreviewRunner(compiler),
            paramDefinitions,
            new HostUnitOfWork(context));

        var created = await service.CreateDraftAsync(new CreateRuleAuthoringDraftCommand(
            RuleSetScopeType.TestItem,
            "DIM_001",
            "1.0.0",
            "1.0",
            AuthoringSourceFormat.Dsl,
            "ruleset version \"1.0.0\" schemaVersion \"1.0\"\nrule R-1 priority 10\nwhen A == 1\n{ X = 1 }"));

        Assert.True(created.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, created.Error!.Code);
        Assert.Contains(created.Error.Details, detail => detail.Contains("AUTHORING_DSL_SYNTAX"));
        Assert.Equal(0, context.Set<RuleSetPublication>().Count());
        Assert.Equal(0, context.Set<RuleSetAuthoringDocument>().Count());
    }

    /// <summary>验证 Authoring 期严格目标参数语义校验：缺失/未激活 ParamDefinition 在 Preview/CreateDraft 均阻断。</summary>
    [Fact]
    public async Task AuthoringFlow_SemanticValidationBlocksMissingOrInactiveTargetParameters()
    {
        var databaseName = Guid.NewGuid().ToString("N");
        var options = new DbContextOptionsBuilder<HostDbContext>()
            .UseInMemoryDatabase(databaseName)
            .Options;
        var clock = new MutableClock(new DateTime(2026, 12, 24, 20, 30, 0, DateTimeKind.Utc));
        using var context = new HostDbContext(options, clock);

        var publications = new RuleSetPublicationRepository(context);
        var documents = new RuleSetAuthoringDocumentRepository(context);
        var paramDefinitions = new ParamDefinitionRepository(context);
        var compiler = new RuleAuthoringCompiler();
        var service = new RuleAuthoringApplicationService(
            publications,
            documents,
            compiler,
            new RuleAuthoringPreviewRunner(compiler),
            paramDefinitions,
            new HostUnitOfWork(context));

        const string dsl = "ruleset version \"1.0.0\" schemaVersion \"1.0\"\nrule R-1 priority 10\nwhen BuyerCode == \"X\"\nthen { MissingParam = 1 }";

        var preview = await service.PreviewAsync(new PreviewRuleAuthoringCommand(
            AuthoringSourceFormat.Dsl,
            dsl,
            Conditions: new Dictionary<string, object?> { ["BuyerCode"] = "X" }));
        Assert.True(preview.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, preview.Error!.Code);
        Assert.Contains(preview.Error.Details, detail => detail.Contains(HostParameterValidationReasonCodes.DefinitionNotFound));

        var createMissing = await service.CreateDraftAsync(new CreateRuleAuthoringDraftCommand(
            RuleSetScopeType.TestItem, "DIM_001", "1.0.0", "1.0", AuthoringSourceFormat.Dsl, dsl));
        Assert.True(createMissing.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, createMissing.Error!.Code);
        Assert.Contains(createMissing.Error.Details, detail => detail.Contains(HostParameterValidationReasonCodes.DefinitionNotFound));
        Assert.Equal(0, context.Set<RuleSetPublication>().Count());
        Assert.Equal(0, context.Set<RuleSetAuthoringDocument>().Count());

        var inactive = ParamDefinition.Create(ParamDefinitionId.Create("MissingParam"), ParamValueType.Number);
        await paramDefinitions.AddAsync(inactive);
        await context.SaveChangesAsync();

        var createInactive = await service.CreateDraftAsync(new CreateRuleAuthoringDraftCommand(
            RuleSetScopeType.TestItem, "DIM_001", "1.0.0", "1.0", AuthoringSourceFormat.Dsl, dsl));
        Assert.True(createInactive.IsFailure);
        Assert.Equal(HostErrorCodes.DomainRuleViolation, createInactive.Error!.Code);
        Assert.Contains(createInactive.Error.Details, detail => detail.Contains(HostParameterValidationReasonCodes.DefinitionInactive));
        Assert.Equal(0, context.Set<RuleSetPublication>().Count());
    }

    private static async Task AddActiveParamDefinitionAsync(
        ParamDefinitionRepository repository,
        string paramName,
        ParamValueType valueType)
    {
        var definition = ParamDefinition.Create(ParamDefinitionId.Create(paramName), valueType);
        definition.Activate();
        await repository.AddAsync(definition);
    }

    private sealed class MutableClock : IClock
    {
        public MutableClock(DateTime utcNow) => UtcNow = utcNow;
        public DateTime UtcNow { get; set; }
    }
}

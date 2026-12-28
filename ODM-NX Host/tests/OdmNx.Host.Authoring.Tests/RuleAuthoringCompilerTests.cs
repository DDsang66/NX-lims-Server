using System.Text.Json;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Dto;
using OdmNx.Host.Authoring.Preview;
using OdmNx.Host.Authoring.Serialization;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Authoring.Tests;

public sealed class RuleAuthoringCompilerTests
{
    private const string CanonicalJson = """
    {
      "version": "1.0.0",
      "schemaVersion": "1.0",
      "rules": [
        {
          "ruleId": "R-PREWASH-001",
          "priority": 10,
          "isActive": true,
          "stopOnMatch": false,
          "condition": {
            "$type": "and",
            "children": [
              {
                "$type": "comparison",
                "left": { "$type": "field", "path": "NeedWash" },
                "operator": "Equal",
                "right": { "$type": "literal", "value": true }
              },
              {
                "$type": "comparison",
                "left": { "$type": "field", "path": "FabricStructure" },
                "operator": "NotEqual",
                "right": { "$type": "literal", "value": "Knitted" }
              }
            ]
          },
          "actions": [
            {
              "targetParameter": "RequirementMode",
              "value": { "$type": "literal", "value": "Washed" }
            },
            {
              "targetParameter": "WashCycles",
              "value": { "$type": "literal", "value": 5 }
            }
          ]
        },
        {
          "ruleId": "R-PILLING-001",
          "priority": 20,
          "isActive": true,
          "stopOnMatch": false,
          "condition": {
            "$type": "and",
            "children": [
              { "$type": "exists", "value": { "$type": "field", "path": "TierCode" } },
              {
                "$type": "in",
                "value": { "$type": "field", "path": "TierCode" },
                "values": [
                  { "$type": "literal", "value": "A" },
                  { "$type": "literal", "value": "B" }
                ]
              }
            ]
          },
          "actions": [
            {
              "targetParameter": "PillingGradeOriginal",
              "value": {
                "$type": "switch",
                "discriminant": { "$type": "field", "path": "TierCode" },
                "cases": [
                  { "when": { "$type": "literal", "value": "A" }, "then": { "$type": "literal", "value": "Alpha" } },
                  { "when": { "$type": "literal", "value": "B" }, "then": { "$type": "literal", "value": "Beta" } }
                ],
                "default": { "$type": "literal", "value": "Other" }
              }
            }
          ]
        }
      ]
    }
    """;

    private const string SampleDsl = """
    ruleset version "1.0.0" schemaVersion "1.0"

    rule R-PREWASH-001 priority 10 isActive true stopOnMatch false
    when NeedWash == true and FabricStructure != "Knitted"
    then {
      RequirementMode = "Washed"
      WashCycles = 5
    }

    rule R-PILLING-001 priority 20 isActive true stopOnMatch false
    when exists(TierCode) and TierCode in ["A", "B"]
    then {
      PillingGradeOriginal = switch TierCode {
        "A" => "Alpha"
        "B" => "Beta"
        else => "Other"
      }
    }
    """;

    [Fact]
    public async Task Compile_CanonicalJson_ValidatesAndPreviews()
    {
        var compiler = new RuleAuthoringCompiler();
        var result = compiler.Compile(RuleAuthoringSource.FromJson(CanonicalJson));
        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        Assert.Empty(result.Diagnostics);
        Assert.NotNull(result.Snapshot);
        Assert.Equal("1.0.0", result.Snapshot!.Version);
        Assert.Equal(2, result.Snapshot.Rules.Count);
        Assert.NotNull(result.CanonicalJson);
        Assert.Equal(RuleAuthoringJson.ComputeContentHash(result.CanonicalJson!), result.ContentHash);
        Assert.Equal(2, result.Descriptions.Count);

        var runner = new RuleAuthoringPreviewRunner(compiler);
        var preview = await runner.PreviewAsync(new RuleAuthoringPreviewRequest
        {
            Source = RuleAuthoringSource.FromJson(CanonicalJson),
            Conditions = new Dictionary<string, object?>
            {
                ["NeedWash"] = true,
                ["FabricStructure"] = "Woven",
                ["TierCode"] = "A"
            }
        });

        Assert.True(preview.Compilation.IsValid);
        Assert.Equal("Washed", preview.Parameters["RequirementMode"]);
        Assert.Equal(5L, Convert.ToInt64(preview.Parameters["WashCycles"]));
        Assert.Equal("Alpha", preview.Parameters["PillingGradeOriginal"]);
        Assert.Equal(2, preview.RuleTraces.Count);
        Assert.All(preview.RuleTraces, trace => Assert.True(trace.Matched));

        var invalid = compiler.Compile(RuleAuthoringSource.FromJson(
            CanonicalJson.Replace("\"ruleId\": \"R-PILLING-001\"", "\"ruleId\": \"R-PREWASH-001\"")));
        Assert.False(invalid.IsValid);
        Assert.Null(invalid.Snapshot);
        Assert.NotEmpty(invalid.Diagnostics);
        Assert.Contains(invalid.Diagnostics, diagnostic => diagnostic.Severity == RuleAuthoringDiagnosticSeverity.Error);
    }

    [Fact]
    public void Compile_StructuredDto_BuilderProducesExpectedAst()
    {
        var model = RuleSetAuthoringBuilder.RuleSet("1.0.0")
            .Rule("R-PREWASH-001", 10, rule => rule
                .When(ConditionAuthoring.And(
                    ConditionAuthoring.Equal(ValueAuthoring.Field("NeedWash"), ValueAuthoring.Literal(true)),
                    ConditionAuthoring.NotEqual(ValueAuthoring.Field("FabricStructure"), ValueAuthoring.Literal("Knitted"))))
                .Then(
                    ActionAuthoring.Assign("RequirementMode", ValueAuthoring.Literal("Washed")),
                    ActionAuthoring.Assign("WashCycles", ValueAuthoring.Literal(5))))
            .Build();

        var dtoJson = JsonSerializer.Serialize(model, RuleAuthoringJson.Options);
        var compiler = new RuleAuthoringCompiler();
        var result = compiler.Compile(RuleAuthoringSource.FromStructuredDto(dtoJson));

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        var rule = Assert.Single(result.Snapshot!.Rules);
        var and = Assert.IsType<AndNode>(rule.Condition);
        Assert.Equal(2, and.Children.Count);
        var left = Assert.IsType<ComparisonNode>(and.Children[0]);
        Assert.Equal(ComparisonOperator.Equal, left.Operator);
        Assert.Equal("NeedWash", Assert.IsType<FieldExpression>(left.Left).Path);
        Assert.Equal("true", JsonSerializer.Serialize(Assert.IsType<LiteralExpression>(left.Right).Value));
        Assert.Equal(new[] { "RequirementMode", "WashCycles" }, rule.Actions.Select(action => action.TargetParameter));

        var invalid = compiler.Compile(RuleAuthoringSource.FromStructuredDto("{ not-json"));
        Assert.False(invalid.IsValid);
        Assert.Contains(invalid.Diagnostics, diagnostic =>
            diagnostic.Code == RuleAuthoringDiagnosticCodes.DtoInvalid);
    }

    [Fact]
    public async Task Compile_Dsl_ProducesEquivalentAstAndReportsSyntaxDiagnostics()
    {
        var compiler = new RuleAuthoringCompiler();
        var dslResult = compiler.Compile(RuleAuthoringSource.FromDsl(SampleDsl));
        Assert.True(dslResult.IsValid, string.Join("; ", dslResult.Diagnostics.Select(d => d.Message)));

        var jsonResult = compiler.Compile(RuleAuthoringSource.FromJson(CanonicalJson));
        Assert.True(jsonResult.IsValid);
        Assert.Equal(
            RuleAuthoringJson.SerializeCanonical(jsonResult.Snapshot!),
            RuleAuthoringJson.SerializeCanonical(dslResult.Snapshot!));

        var runner = new RuleAuthoringPreviewRunner(compiler);
        var preview = await runner.PreviewAsync(new RuleAuthoringPreviewRequest
        {
            Source = RuleAuthoringSource.FromDsl(SampleDsl),
            Conditions = new Dictionary<string, object?>
            {
                ["NeedWash"] = true,
                ["FabricStructure"] = "Woven",
                ["TierCode"] = "B"
            }
        });
        Assert.Equal("Washed", preview.Parameters["RequirementMode"]);
        Assert.Equal("Beta", preview.Parameters["PillingGradeOriginal"]);

        var knitted = await runner.PreviewAsync(new RuleAuthoringPreviewRequest
        {
            Source = RuleAuthoringSource.FromDsl(SampleDsl),
            Conditions = new Dictionary<string, object?>
            {
                ["NeedWash"] = true,
                ["FabricStructure"] = "Knitted",
                ["TierCode"] = "A"
            }
        });
        Assert.False(knitted.Parameters.ContainsKey("RequirementMode"));
        Assert.Equal("Alpha", knitted.Parameters["PillingGradeOriginal"]);
        Assert.Contains(knitted.RuleTraces, trace =>
            trace.RuleId == "R-PREWASH-001" && !trace.Matched &&
            trace.ReasonCode == RuleMatchReasonCodes.NotMatched);

        var invalid = compiler.Compile(RuleAuthoringSource.FromDsl(
            "ruleset version \"1.0.0\" schemaVersion \"1.0\"\nrule R-1 priority 10\nwhen A == 1\n{ X = 1 }"));
        Assert.False(invalid.IsValid);
        var diagnostic = Assert.Single(invalid.Diagnostics);
        Assert.Equal(RuleAuthoringDiagnosticCodes.DslSyntax, diagnostic.Code);
        Assert.NotNull(diagnostic.Line);
        Assert.NotNull(diagnostic.Column);
    }

    [Fact]
    public void Compile_Template_ExpandsAndDetectsMissingOrCyclicTemplates()
    {
        const string templateDsl = """
        template PreWashEligible = NeedWash == true and FabricStructure != "Knitted"

        ruleset version "1.0.0" schemaVersion "1.0"

        rule R-PREWASH-001 priority 10
        when PreWashEligible
        then {
          RequirementMode = "Washed"
          WashCycles = 5
        }
        """;

        var compiler = new RuleAuthoringCompiler();
        var expanded = compiler.Compile(RuleAuthoringSource.FromDsl(templateDsl));
        Assert.True(expanded.IsValid, string.Join("; ", expanded.Diagnostics.Select(d => d.Message)));
        Assert.DoesNotContain("PreWashEligible", expanded.CanonicalJson!);
        var condition = Assert.IsType<AndNode>(Assert.Single(expanded.Snapshot!.Rules).Condition);
        Assert.Equal(2, condition.Children.Count);

        var separateTemplate = compiler.Compile(RuleAuthoringSource.FromDsl(
            """
            ruleset version "1.0.0" schemaVersion "1.0"
            rule R-PREWASH-001 priority 10
            when PreWashEligible
            then { RequirementMode = "Washed" }
            """,
            templateText: "template PreWashEligible = NeedWash == true and FabricStructure != \"Knitted\""));
        Assert.True(separateTemplate.IsValid, string.Join("; ", separateTemplate.Diagnostics.Select(d => d.Message)));

        var missing = compiler.Compile(RuleAuthoringSource.FromDsl(
            """
            ruleset version "1.0.0" schemaVersion "1.0"
            rule R-1 priority 10
            when MissingTemplate
            then { X = 1 }
            """));
        Assert.False(missing.IsValid);
        Assert.Contains(missing.Diagnostics, diagnostic =>
            diagnostic.Code == RuleAuthoringDiagnosticCodes.MacroNotFound);

        var cyclic = compiler.Compile(RuleAuthoringSource.FromDsl(
            """
            template A = B
            template B = A
            ruleset version "1.0.0" schemaVersion "1.0"
            rule R-1 priority 10
            when A
            then { X = 1 }
            """));
        Assert.False(cyclic.IsValid);
        Assert.Contains(cyclic.Diagnostics, diagnostic =>
            diagnostic.Code == RuleAuthoringDiagnosticCodes.MacroExpansionError);
    }
}

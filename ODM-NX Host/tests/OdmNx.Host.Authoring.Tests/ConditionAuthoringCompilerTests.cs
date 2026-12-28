using System.Text.Json;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Serialization;
using OdmNx.ParamEngine.Core.Expressions;
using Xunit;

namespace OdmNx.Host.Authoring.Tests;

public sealed class ConditionAuthoringCompilerTests
{
    [Fact]
    public void DslCondition_CompilesToCanonicalConditionJson_WithDescription()
    {
        var compiler = new ConditionAuthoringCompiler();
        var result = compiler.Compile(new ConditionAuthoringRequest
        {
            Format = RuleAuthoringFormat.Dsl,
            SourceText = "BuyerCode == \"SFL_NGB_10001\" and PillingCycle >= 2000"
        });

        Assert.True(result.IsValid, string.Join("; ", result.Diagnostics.Select(item => item.Message)));
        Assert.NotNull(result.ConditionJson);
        Assert.False(string.IsNullOrWhiteSpace(result.Description));

        var node = JsonSerializer.Deserialize<ConditionNode>(result.ConditionJson!, RuleAuthoringJson.Options);
        var and = Assert.IsType<AndNode>(node);
        Assert.Equal(2, and.Children.Count);
    }

    [Fact]
    public void ConditionApi_RoundTripsCanonicalConditionJson()
    {
        var compiler = new ConditionAuthoringCompiler();
        var dsl = compiler.Compile(new ConditionAuthoringRequest
        {
            Format = RuleAuthoringFormat.Dsl,
            SourceText = "not isMissing(Mode) or Mode == \"Washed-Sample Mode\""
        });
        Assert.True(dsl.IsValid);

        var roundTrip = compiler.Compile(new ConditionAuthoringRequest
        {
            Format = RuleAuthoringFormat.CanonicalJson,
            SourceText = dsl.ConditionJson!
        });
        Assert.True(roundTrip.IsValid, string.Join("; ", roundTrip.Diagnostics.Select(item => item.Message)));
        Assert.Equal(dsl.ConditionJson, roundTrip.ConditionJson);
        Assert.Equal(dsl.Description, roundTrip.Description);
    }

    [Fact]
    public void InvalidDslCondition_ReturnsDiagnosticsWithoutThrowing()
    {
        var compiler = new ConditionAuthoringCompiler();
        var result = compiler.Compile(new ConditionAuthoringRequest
        {
            Format = RuleAuthoringFormat.Dsl,
            SourceText = "BuyerCode =="
        });

        Assert.False(result.IsValid);
        Assert.Null(result.ConditionJson);
        var diagnostic = Assert.Single(result.Diagnostics);
        Assert.Equal(RuleAuthoringDiagnosticCodes.DslSyntax, diagnostic.Code);
    }
}

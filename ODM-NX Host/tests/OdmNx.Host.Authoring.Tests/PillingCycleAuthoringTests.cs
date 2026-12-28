using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Preview;
using Xunit;

namespace OdmNx.Host.Authoring.Tests;

public sealed class PillingCycleAuthoringTests
{
    [Fact]
    public async Task PillingCycleDsl_CompilesAndEvaluatesAnimalPlantSynthetic()
    {
        var dsl = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "standard-logic", "pilling-cycle-sfl-ngb-10001.v1.dsl"));
        var compiler = new RuleAuthoringCompiler();
        var compilation = compiler.Compile(RuleAuthoringSource.FromDsl(dsl));
        Assert.True(compilation.IsValid, string.Join("; ", compilation.Diagnostics.Select(d => d.Message)));

        var runner = new RuleAuthoringPreviewRunner(compiler);
        async Task<IReadOnlyDictionary<string, object?>> Run(string menuName, params (string Name, int Percent)[] fibers)
        {
            var preview = await runner.PreviewAsync(new RuleAuthoringPreviewRequest
            {
                Source = RuleAuthoringSource.FromDsl(dsl),
                Conditions = new Dictionary<string, object?>
                {
                    ["BuyerCode"] = "SFL_NGB_10001",
                    ["Manual"] = new Dictionary<string, object?>
                    {
                        ["SelectedPackage"] = new Dictionary<string, object?>
                        {
                            ["MenuName"] = menuName
                        }
                    },
                    ["FiberContent"] = fibers.Select(fiber => new Dictionary<string, object?>
                    {
                        ["Name"] = fiber.Name,
                        ["Percent"] = fiber.Percent
                    }).ToArray()
                }
            });
            return preview.Parameters;
        }

        var plant = await Run("Knit Package", ("Cotton", 70), ("Polyester", 20), ("Ramie", 10));
        Assert.Equal(14400L, Convert.ToInt64(plant["PillingCycle"]));

        var animal = await Run("Knit Package", ("Cotton", 60), ("Wool", 10), ("Polyester", 30));
        Assert.True(animal.ContainsKey("PillingCycle"), compilation.CanonicalJson);
        Assert.Equal(7200L, Convert.ToInt64(animal["PillingCycle"]));
    }
}

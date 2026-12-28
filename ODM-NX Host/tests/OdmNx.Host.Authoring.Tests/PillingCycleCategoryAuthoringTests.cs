using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Authoring.Preview;
using Xunit;

namespace OdmNx.Host.Authoring.Tests;

public sealed class PillingCycleCategoryAuthoringTests
{
    [Fact]
    public async Task PillingCycleCategoryDsl_ExpressesMajorityCategoryWithoutEnumeratingFiberNames()
    {
        var dsl = await File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "standard-logic", "pilling-cycle-sfl-ngb-10001-category.v1.dsl"));
        var compiler = new RuleAuthoringCompiler();
        var compilation = compiler.Compile(RuleAuthoringSource.FromDsl(dsl));
        Assert.True(compilation.IsValid, string.Join("; ", compilation.Diagnostics.Select(d => d.Message)));
        Assert.DoesNotContain("Cotton", compilation.CanonicalJson!);
        Assert.DoesNotContain("Polyester", compilation.CanonicalJson!);
        Assert.Contains("\"path\":\"f.Category\"", compilation.CanonicalJson!);

        var runner = new RuleAuthoringPreviewRunner(compiler);
        async Task<long> Run(params (string Name, string Category, int Percent)[] fibers)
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
                            ["MenuName"] = "Knit Package"
                        }
                    },
                    ["FiberContent"] = fibers.Select(fiber => new Dictionary<string, object?>
                    {
                        ["Name"] = fiber.Name,
                        ["Category"] = fiber.Category,
                        ["Percent"] = fiber.Percent
                    }).ToArray()
                }
            });
            Assert.True(preview.Compilation.IsValid);
            Assert.True(preview.Parameters.ContainsKey("PillingCycle"));
            return Convert.ToInt64(preview.Parameters["PillingCycle"]);
        }

        // 植物类别合计 70% 最大 → 14400（即使含 10% 动物纤维，也按最多的类别决 定）
        Assert.Equal(14400L, await Run(
            ("Cotton", "Plant", 50),
            ("Ramie", "Plant", 20),
            ("Wool", "Animal", 10),
            ("Polyester", "Synthetic", 20)));

        // 合成+人造类别合计 60% 最大 → 10800
        Assert.Equal(10800L, await Run(
            ("Polyester", "Synthetic", 50),
            ("Viscose", "ManMade", 10),
            ("Cotton", "Plant", 40)));

        // 动物类别合计 60% 最大 → 7200
        Assert.Equal(7200L, await Run(
            ("Wool", "Animal", 60),
            ("Cotton", "Plant", 20),
            ("Polyester", "Synthetic", 20)));
    }
}

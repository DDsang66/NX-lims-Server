using System.Text.Json;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Core.Validation;
using Xunit;

namespace OdmNx.ParamEngine.Tests.Runtime;

public sealed class EvaluationErrorMapperTests
{
    /// <summary>验证规则集不存在异常映射为 RULE_SET_NOT_FOUND 并保留 traceId。</summary>
    [Fact]
    public void RuleSetNotFound_MapsToRuleSetNotFoundCode()
    {
        var response = EvaluationErrorMapper.FromException(new RuleSetNotFoundException("1.0.0"), "trace-1");

        Assert.Equal(ParamEngineErrorCodes.RuleSetNotFound, response.Error.Code);
        Assert.Equal("trace-1", response.Error.TraceId);
        Assert.Empty(response.Error.Issues);
    }

    /// <summary>验证规则集校验异常映射为 RULE_SET_VALIDATION_FAILED 并携带全部问题。</summary>
    [Fact]
    public void RuleSetValidationFailed_MapsIssues()
    {
        var validationResult = new RuleSetValidationResult(new[]
        {
            new RuleSetValidationIssue("function.unknown", "Unknown function 'foo'.", "R-1", "rules[0].condition")
        });
        var exception = new RuleSetValidationException(validationResult);

        var response = EvaluationErrorMapper.FromException(exception, "trace-2");

        Assert.Equal(ParamEngineErrorCodes.RuleSetValidationFailed, response.Error.Code);
        var issue = Assert.Single(response.Error.Issues);
        Assert.Equal("function.unknown", issue.Code);
        Assert.Equal("R-1", issue.RuleId);
        Assert.Equal("rules[0].condition", issue.Path);
    }

    /// <summary>验证参数非法异常映射为 REQUEST_INVALID，其他异常映射为 EVALUATION_FAILED 且不泄露内部消息。</summary>
    [Fact]
    public void ArgumentAndUnknownExceptions_MapAsExpected()
    {
        var argument = EvaluationErrorMapper.FromException(new ArgumentException("bad input"), "trace-3");
        Assert.Equal(ParamEngineErrorCodes.RequestInvalid, argument.Error.Code);
        Assert.Contains("bad input", argument.Error.Message);

        var unknown = EvaluationErrorMapper.FromException(new InvalidOperationException("secret detail"), "trace-4");
        Assert.Equal(ParamEngineErrorCodes.EvaluationFailed, unknown.Error.Code);
        Assert.DoesNotContain("secret detail", unknown.Error.Message);
    }

    /// <summary>验证统一错误响应按 web camelCase 序列化，且不会输出多余的计算属性。</summary>
    [Fact]
    public void ErrorResponse_SerializesToContractShape()
    {
        var response = ParamEngineErrorResponse.Create(
            ParamEngineErrorCodes.RuleSetValidationFailed,
            "failed",
            new[] { new ParamEngineErrorIssue("code.one", "message", "R-1", "path") },
            "trace-5");

        var json = JsonSerializer.Serialize(response, new JsonSerializerOptions(JsonSerializerDefaults.Web));

        Assert.Contains("\"error\"", json);
        Assert.Contains("\"code\":\"RULE_SET_VALIDATION_FAILED\"", json);
        Assert.Contains("\"issues\":[{", json);
        Assert.DoesNotContain("issuesOrEmpty", json);
    }
}

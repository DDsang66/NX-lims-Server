using System.Text.Json;
using System.Text.Json.Serialization;
using OdmNx.ParamEngine.Application.Contracts;
using OdmNx.ParamEngine.Application.Evaluation;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Ports;
using OdmNx.ParamEngine.Core.Expressions;
using OdmNx.ParamEngine.Core.Validation;
using OdmNx.ParamEngine.Infrastructure.Adapters;

var builder = WebApplication.CreateBuilder(args);

var ruleSetPath = builder.Configuration["ParamEngine:RuleSetPath"]
    ?? Path.Combine(AppContext.BaseDirectory, "sample-ruleset.v1.json");

builder.Services.AddSingleton<IParamRuleSetProvider>(_ => new JsonFileRuleSetProvider(ruleSetPath));
builder.Services.AddSingleton<IConditionEvaluator, ConditionEvaluator>();
builder.Services.AddSingleton<IParamEngineRuntime, ParamEngineRuntime>();

var app = builder.Build();

// 请求反序列化配置：严格匹配交换协议，拒绝未知字段、注释与尾逗号，枚举仅接受字符串（由枚举属性上的转换器控制）。
var requestJsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    PropertyNameCaseInsensitive = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    ReadCommentHandling = JsonCommentHandling.Disallow,
    AllowTrailingCommas = false
};

var responseJsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

// 健康检查：确认 ParamEngine 薄 API Host 已启动。
app.MapGet("/health", () => Results.Ok(new { status = "ok", module = "ParamEngine" }));

// 参数生成入口：严格解析宿主条件请求，调用核心运行时并输出协议化的参数、Trace 或统一错误响应。
app.MapPost("/api/param-engine/evaluate",
    async (HttpContext httpContext,
        IParamEngineRuntime runtime,
        ILogger<Program> logger,
        CancellationToken cancellationToken) =>
    {
        var traceId = httpContext.TraceIdentifier;

        ParamEvaluationRequest? request;
        try
        {
            request = await JsonSerializer.DeserializeAsync<ParamEvaluationRequest>(
                httpContext.Request.Body,
                requestJsonOptions,
                cancellationToken);
        }
        catch (JsonException ex)
        {
            return WriteError(
                ParamEngineErrorResponse.Create(
                    ParamEngineErrorCodes.RequestInvalid,
                    $"Invalid request JSON: {ex.Message}",
                    traceId: traceId),
                StatusCodes.Status400BadRequest);
        }
        catch (NotSupportedException ex)
        {
            return WriteError(
                ParamEngineErrorResponse.Create(
                    ParamEngineErrorCodes.RequestInvalid,
                    $"Unsupported request content: {ex.Message}",
                    traceId: traceId),
                StatusCodes.Status400BadRequest);
        }

        if (request is null ||
            request.Conditions is null ||
            request.StandardIds is null ||
            request.TestItemId is null ||
            !Enum.IsDefined(request.TraceLevel))
        {
            return WriteError(
                ParamEngineErrorResponse.Create(
                    ParamEngineErrorCodes.RequestInvalid,
                    "Request body must include a valid conditions object and well-formed protocol fields.",
                    traceId: traceId),
                StatusCodes.Status400BadRequest);
        }

        try
        {
            var result = await runtime.EvaluateAsync(request, cancellationToken);
            return Results.Json(result, responseJsonOptions);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 客户端已取消请求，无需再写响应体。
            return Results.Empty;
        }
        catch (RuleSetNotFoundException ex)
        {
            return WriteError(EvaluationErrorMapper.FromException(ex, traceId), StatusCodes.Status404NotFound);
        }
        catch (RuleSetValidationException ex)
        {
            return WriteError(EvaluationErrorMapper.FromException(ex, traceId), StatusCodes.Status422UnprocessableEntity);
        }
        catch (ArgumentException ex)
        {
            return WriteError(EvaluationErrorMapper.FromException(ex, traceId), StatusCodes.Status400BadRequest);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "ParamEngine evaluation failed. TraceId={TraceId}", traceId);
            return WriteError(EvaluationErrorMapper.FromException(ex, traceId), StatusCodes.Status500InternalServerError);
        }
    });

app.Run();

// 把统一错误响应按协议 JSON 格式写出；响应字段名使用 web 默认 camelCase。
IResult WriteError(ParamEngineErrorResponse response, int statusCode)
    => Results.Json(response, responseJsonOptions, statusCode: statusCode, contentType: "application/json");

public partial class Program
{
}

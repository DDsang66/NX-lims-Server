using System.Text.Json;
using OdmNx.ParamEngine.Core.Evaluation;
using OdmNx.ParamEngine.Core.Ports;

namespace OdmNx.ParamEngine.Infrastructure.Adapters;

/// <summary>
/// Development/file adapter used by the architecture template and regression tests.
/// Production adapters should read published snapshots from ParamEngineDbContext.
/// </summary>
public sealed class JsonFileRuleSetProvider : IParamRuleSetProvider
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly string _path;

    /// <summary>
    /// 创建基于 JSON 文件的规则集提供者；路径为空时抛出参数异常。
    /// </summary>
    public JsonFileRuleSetProvider(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw new ArgumentException("Rule set path must not be empty.", nameof(path));

        _path = path;
    }

    /// <summary>
    /// 读取 JSON 规则集文件；文件不存在、内容为空或版本不匹配时返回 null。
    /// </summary>
    public async Task<RuleSetSnapshot?> GetAsync(
        string? version,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_path))
            return null;

        await using var stream = File.OpenRead(_path);
        var snapshot = await JsonSerializer.DeserializeAsync<RuleSetSnapshot>(
            stream,
            SerializerOptions,
            cancellationToken);

        if (snapshot is null)
            return null;

        if (!string.IsNullOrWhiteSpace(version) &&
            !string.Equals(snapshot.Version, version, StringComparison.Ordinal))
            return null;

        return snapshot;
    }
}

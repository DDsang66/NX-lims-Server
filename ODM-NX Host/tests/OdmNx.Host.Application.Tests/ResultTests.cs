using OdmNx.Host.Application.Contracts;
using Xunit;

namespace OdmNx.Host.Application.Tests;

public sealed class ResultTests
{
    /// <summary>验证成功/失败结果的构造与错误详情归一化。</summary>
    [Fact]
    public void ResultAndApplicationError_CarryExpectedData()
    {
        var ok = Result.Ok();
        Assert.True(ok.IsSuccess);
        Assert.False(ok.IsFailure);
        Assert.Null(ok.Error);

        var failed = Result.Fail(HostErrorCodes.InvalidRequest, "bad request");
        Assert.True(failed.IsFailure);
        Assert.Equal(HostErrorCodes.InvalidRequest, failed.Error!.Code);
        Assert.Equal("bad request", failed.Error.Message);
        Assert.Empty(failed.Error.Details);

        var withDetails = Result<int>.Fail(
            HostErrorCodes.ConfigurationConflict,
            "conflict",
            new[] { "detail-1", "detail-2" });
        Assert.True(withDetails.IsFailure);
        Assert.Equal(2, withDetails.Error!.Details.Count);
    }

    /// <summary>验证泛型结果 Map 在成功时转换值、失败时保留错误。</summary>
    [Fact]
    public void ResultMap_TransformsSuccessAndPreservesFailure()
    {
        var success = Result<int>.Ok(2).Map(value => value * 3);
        Assert.True(success.IsSuccess);
        Assert.Equal(6, success.Value);

        var failure = Result<int>.Fail(HostErrorCodes.NotFound, "missing").Map(value => value * 3);
        Assert.True(failure.IsFailure);
        Assert.Equal(HostErrorCodes.NotFound, failure.Error!.Code);
    }

    /// <summary>验证空错误码会被拒绝。</summary>
    [Fact]
    public void ApplicationError_RequiresCode()
    {
        Assert.Throws<ArgumentException>(() => new ApplicationError(" ", "message"));
    }

    /// <summary>验证应用层只引用 Domain 与 ODM-NX Application/Core，不引用 EF 或宿主基础设施。</summary>
    [Fact]
    public void ApplicationAssembly_HasNoInfrastructureDependencies()
    {
        var references = typeof(ApplicationAssemblyMarker).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name ?? string.Empty)
            .ToList();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("OdmNx.Host.Infrastructure", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references, name => name.StartsWith("OdmNx.Host.Integration", StringComparison.OrdinalIgnoreCase));
    }
}

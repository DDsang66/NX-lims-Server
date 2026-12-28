using System.Reflection;

namespace OdmNx.Host.Integration;

/// <summary>
/// 宿主集成层程序集标记，供依赖注入扫描与架构测试定位该程序集。
/// </summary>
public static class IntegrationAssemblyMarker
{
    /// <summary>宿主集成层程序集。</summary>
    public static Assembly Assembly => typeof(IntegrationAssemblyMarker).Assembly;
}

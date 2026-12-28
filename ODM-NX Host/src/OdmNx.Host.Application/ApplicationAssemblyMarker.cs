using System.Reflection;

namespace OdmNx.Host.Application;

/// <summary>
/// 宿主应用层程序集标记，供依赖注入扫描与架构测试定位该程序集。
/// </summary>
public static class ApplicationAssemblyMarker
{
    /// <summary>宿主应用层程序集。</summary>
    public static Assembly Assembly => typeof(ApplicationAssemblyMarker).Assembly;
}

using System.Reflection;

namespace OdmNx.Host.Infrastructure;

/// <summary>
/// 宿主基础设施层程序集标记，供依赖注入扫描与架构测试定位该程序集。
/// </summary>
public static class InfrastructureAssemblyMarker
{
    /// <summary>宿主基础设施层程序集。</summary>
    public static Assembly Assembly => typeof(InfrastructureAssemblyMarker).Assembly;
}

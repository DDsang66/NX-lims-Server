using System.Reflection;

namespace OdmNx.Host.Domain;

/// <summary>
/// 宿主领域层程序集标记，供依赖注入扫描与架构测试定位该程序集。
/// </summary>
public static class DomainAssemblyMarker
{
    /// <summary>宿主领域层程序集。</summary>
    public static Assembly Assembly => typeof(DomainAssemblyMarker).Assembly;
}

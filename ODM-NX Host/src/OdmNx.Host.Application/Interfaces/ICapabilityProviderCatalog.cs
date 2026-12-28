using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 能力提供者目录端口：按能力槽位或提供者引用查询 Standard / StandardFamily / ProcedureProfile。
/// 由 Infrastructure 实现；Application 只依赖本端口做提供者选择，不直接访问 EF。
/// </summary>
public interface ICapabilityProviderCatalog
{
    /// <summary>列出声明了指定能力的全部作用域提供者（含非 Active，供诊断使用）。</summary>
    Task<IReadOnlyList<CapabilityProviderDescriptor>> ListByCapabilityAsync(
        string capability,
        CancellationToken cancellationToken = default);

    /// <summary>按类型与标识读取单个提供者作用域；不存在返回 null。</summary>
    Task<CapabilityProviderDescriptor?> GetAsync(
        CapabilityProviderKind kind,
        string scopeKey,
        CancellationToken cancellationToken = default);
}

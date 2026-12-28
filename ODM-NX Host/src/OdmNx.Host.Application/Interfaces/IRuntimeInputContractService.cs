using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>
/// 运行时输入契约服务：在只读解析套餐/适用性/控制层/需求组激活后，
/// 返回当前需要填写的 Condition Context 字段与需要补充的选择项（不落库）。
/// </summary>
public interface IRuntimeInputContractService
{
    /// <summary>解析指定 TestItem/Standard/Buyer 上下文下的运行时输入契约。</summary>
    Task<Result<RuntimeInputContractV1>> GetAsync(
        RuntimeInputContractRequestV1 request,
        CancellationToken cancellationToken = default);
}

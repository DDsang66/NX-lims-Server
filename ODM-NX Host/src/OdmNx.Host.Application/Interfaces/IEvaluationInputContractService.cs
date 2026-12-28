using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Exchange;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>计算输入契约服务：由 Host 根据自身配置与规则集导出所需 Condition Context 字段描述。</summary>
public interface IEvaluationInputContractService
{
    /// <summary>解析并返回指定测试项/标准/买家上下文下的输入契约（只读元数据，不执行规则）。</summary>
    Task<Result<EvaluationInputContractV1>> GetAsync(
        EvaluationInputContractRequestV1 request,
        CancellationToken cancellationToken = default);
}

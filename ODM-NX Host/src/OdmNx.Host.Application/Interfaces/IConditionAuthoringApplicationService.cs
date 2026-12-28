using OdmNx.Host.Application.Contracts;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>条件编写应用服务端口：统一编译需求组激活条件与适用性策略条件。</summary>
public interface IConditionAuthoringApplicationService
{
    /// <summary>编译条件源并返回规范 ConditionNode JSON、可读描述与诊断；不落库。</summary>
    Task<Result<ConditionCompilationDto>> CompileAsync(
        CompileConditionCommand command,
        CancellationToken cancellationToken = default);
}

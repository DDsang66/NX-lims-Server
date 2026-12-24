using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.PhysicalWeightContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.PhysicalWeightContext;

/// <summary>克重页「系统单」读取服务接口</summary>
public interface IPhysicalWeightSystemOrderService : IScopedDependency
{
    Task<Result<List<PhysicalWeightSystemOrderDto>>> GetSystemOrdersAsync(CancellationToken ct);
}

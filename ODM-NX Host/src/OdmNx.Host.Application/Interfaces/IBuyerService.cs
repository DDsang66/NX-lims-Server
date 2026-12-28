using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Interfaces;

/// <summary>买家、套餐、套餐行与买家 manual 策略应用服务端口。</summary>
public interface IBuyerService
{
    /// <summary>创建买家。</summary>
    Task<Result<BuyerDto>> CreateAsync(CreateBuyerCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新买家基本信息与默认套餐选择策略。</summary>
    Task<Result<BuyerDto>> UpdateAsync(UpdateBuyerCommand command, CancellationToken cancellationToken = default);

    /// <summary>变更买家状态。</summary>
    Task<Result<BuyerDto>> ChangeStatusAsync(string buyerId, ScopeStatus status, CancellationToken cancellationToken = default);

    /// <summary>查询买家及套餐/策略。</summary>
    Task<Result<BuyerDto>> GetAsync(string buyerId, CancellationToken cancellationToken = default);

    /// <summary>添加套餐。</summary>
    Task<Result<BuyerDto>> AddPackageAsync(AddBuyerPackageCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新套餐基本信息。</summary>
    Task<Result<BuyerDto>> UpdatePackageAsync(UpdateBuyerPackageCommand command, CancellationToken cancellationToken = default);

    /// <summary>移除套餐。</summary>
    Task<Result<BuyerDto>> RemovePackageAsync(string buyerId, string packageId, CancellationToken cancellationToken = default);

    /// <summary>添加套餐行（校验目标 TestItem/Standard/StandardFamily 存在）。</summary>
    Task<Result<BuyerDto>> AddPackageLineAsync(AddPackageLineCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新套餐行（校验目标 TestItem/Standard/StandardFamily 存在）。</summary>
    Task<Result<BuyerDto>> UpdatePackageLineAsync(UpdatePackageLineCommand command, CancellationToken cancellationToken = default);

    /// <summary>移除套餐行。</summary>
    Task<Result<BuyerDto>> RemovePackageLineAsync(
        string buyerId,
        string packageId,
        string lineId,
        CancellationToken cancellationToken = default);

    /// <summary>添加买家 manual 策略（校验目标参数存在且 Active）。</summary>
    Task<Result<BuyerDto>> AddManualPolicyAsync(AddBuyerManualPolicyCommand command, CancellationToken cancellationToken = default);

    /// <summary>更新买家 manual 策略（校验目标参数存在且 Active）。</summary>
    Task<Result<BuyerDto>> UpdateManualPolicyAsync(UpdateBuyerManualPolicyCommand command, CancellationToken cancellationToken = default);

    /// <summary>移除买家 manual 策略。</summary>
    Task<Result<BuyerDto>> RemoveManualPolicyAsync(string buyerId, string policyKey, CancellationToken cancellationToken = default);

    /// <summary>查询全部买家及套餐/策略。</summary>
    Task<Result<IReadOnlyList<BuyerDto>>> ListAsync(CancellationToken cancellationToken = default);
}

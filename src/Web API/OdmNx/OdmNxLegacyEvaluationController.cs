using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.ParamEngineContext.ConditionPoolContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.ParamEngineContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API.OdmNx
{
    /// <summary>
    /// 旧业务检测单 → ODM-NX 求值端口的验证入口：
    /// 使用真实 CheckList / CheckListItem / ConditionPool 数据调用 IOdmNxEvaluationPort，不修改旧检测单数据。
    /// </summary>
    [ApiController]
    [Route("api/odm-nx/legacy-evaluation")]
    public sealed class OdmNxLegacyEvaluationController : ControllerBase
    {
        private const string HostNotFound = "HOST_NOT_FOUND";
        private readonly ICheckListRepository _checkLists;
        private readonly IConditionPoolRepository _conditionPools;
        private readonly IOdmNxEvaluationPort _hostPort;
        private readonly IOdmNxCheckListEvaluationRouter _router;

        public OdmNxLegacyEvaluationController(
            ICheckListRepository checkLists,
            IConditionPoolRepository conditionPools,
            IOdmNxEvaluationPort hostPort,
            IOdmNxCheckListEvaluationRouter router)
        {
            _checkLists = checkLists ?? throw new ArgumentNullException(nameof(checkLists));
            _conditionPools = conditionPools ?? throw new ArgumentNullException(nameof(conditionPools));
            _hostPort = hostPort ?? throw new ArgumentNullException(nameof(hostPort));
            _router = router ?? throw new ArgumentNullException(nameof(router));
        }

        /// <summary>返回旧业务路由当前模式（Legacy / Host / Shadow）。</summary>
        [HttpGet("mode")]
        public Result<OdmNxLegacyEvaluationModeView> GetMode()
            => Result<OdmNxLegacyEvaluationModeView>.Ok(new OdmNxLegacyEvaluationModeView(_router.Mode));

        /// <summary>强制通过 IOdmNxEvaluationPort（Host 链路）对旧检测单逐项逐测点求值；只读旧数据。</summary>
        [HttpPost("checklists/{checkListId:guid}/host")]
        public async Task<Result<OdmNxLegacyEvaluationCheckListView>> EvaluateWithHostAsync(
            Guid checkListId,
            CancellationToken ct)
        {
            var checkList = await _checkLists.GetByIdAsync(new CheckListId(checkListId), ct);
            if (checkList is null)
            {
                return Result<OdmNxLegacyEvaluationCheckListView>.Fail(
                    $"CheckList '{checkListId}' was not found.",
                    HostNotFound);
            }

            var pools = (await _conditionPools.GetByCheckListIdAsync(checkList.Id, ct))?.ToList()
                        ?? new List<ConditionPool>();
            if (pools.Count == 0)
            {
                return Result<OdmNxLegacyEvaluationCheckListView>.Fail(
                    $"CheckList '{checkListId}' has no ConditionPool.",
                    HostNotFound);
            }

            var itemViews = new List<OdmNxLegacyEvaluationItemView>();
            foreach (var item in checkList.Items)
            {
                var standardIds = (item.StandardIds ?? Enumerable.Empty<Domain.Aggregeates.Standard.ValueObj.StandardId?>())
                    .Where(standard => standard is not null && !string.IsNullOrWhiteSpace(standard.Value))
                    .Select(standard => standard!.Value)
                    .ToArray();
                var samples = item.Samples?.Count > 0 ? item.Samples : new List<string> { "*" };
                var sampleViews = new List<OdmNxLegacyEvaluationSampleView>();
                foreach (var sample in samples)
                {
                    var pool = pools.FirstOrDefault(candidate => candidate.TestPoints.Contains(sample))
                               ?? pools.FirstOrDefault();
                    if (pool is null)
                    {
                        sampleViews.Add(new OdmNxLegacyEvaluationSampleView(
                            sample,
                            null,
                            false,
                            HostNotFound,
                            "No ConditionPool matched the sample.",
                            new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)));
                        continue;
                    }

                    var result = await _hostPort.EvaluateAsync(item, pool, null, ct);
                    if (result.IsFailure)
                    {
                        sampleViews.Add(new OdmNxLegacyEvaluationSampleView(
                            sample,
                            pool.Id?.Value,
                            false,
                            result.ErrorCode,
                            result.Error,
                            new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)));
                        continue;
                    }

                    sampleViews.Add(new OdmNxLegacyEvaluationSampleView(
                        sample,
                        pool.Id?.Value,
                        true,
                        null,
                        null,
                        result.Value?.Values ??
                        new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)));
                }

                itemViews.Add(new OdmNxLegacyEvaluationItemView(
                    item.Id,
                    item.TestItemId?.Value,
                    standardIds,
                    sampleViews));
            }

            return Result<OdmNxLegacyEvaluationCheckListView>.Ok(
                new OdmNxLegacyEvaluationCheckListView(checkListId, "Host", itemViews));
        }
    }
}

using DocumentFormat.OpenXml.Bibliography;
using Microsoft.AspNetCore.Mvc;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.CheckListContext;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Application.Service.CheckListContext;
using NX_lims_Softlines_Command_System.src.Application.Service.DataSheetContext;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Web_API
{
    [ApiController]
    [Route("api/[controller]")]
    public class CheckListController : ControllerBase
    {
        private readonly ICheckListAppService _checkListAppService;
        private readonly DataSheetService _dataSheetService;

        // 1. 通过构造函数依赖注入 AppService
        public CheckListController(ICheckListAppService checkListAppService, DataSheetService dataSheetService)
        {
            _checkListAppService = checkListAppService;
            _dataSheetService = dataSheetService;
        }

        /// <summary>
        /// 添加测试列表
        /// </summary>
        /// <returns></returns>
        [HttpPost("add")]
        public async Task<Result> AddCheckLIst([FromBody] AddCheckListDto dto,CancellationToken ct)
        {
            var result = await _checkListAppService.AddCheckList(dto, ct);

            return Result.Ok();
        }

        /// <summary>
        /// 修改测试列表
        /// </summary>
        /// <param name="dto"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpPut("update")]
        public async Task<Result> UpdateCheckList([FromBody] UpdateCheckListDto dto, CancellationToken ct) 
        {
            var result = await _checkListAppService.UpdateCheckList(dto,ct);

            return Result.Ok();
        }

        /// <summary>
        /// 根据ID查询测试列表
        /// </summary>
        /// <param name="checkListId"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpGet("{checkListId}")]
        public async Task<Result<CheckListResponseDto>> GetCheckListById(Guid checkListId, CancellationToken ct) 
        {
            var result = await _checkListAppService.GetCheckListAsync(checkListId,ct);

            return result;
        }

        /// <summary>
        /// 计算参数
        /// </summary>
        /// <param name="checkListId"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        [HttpPut("{checkListId}/generate-param")]
        public async Task<Result> GenerateParam(Guid checkListId, CancellationToken ct)
        {
            var result = await _checkListAppService.CalculateParamAsync(checkListId,ct);

            return result;
        }

        /// <summary>
        /// Approve：只允许 Completed → Approved，并联动 ChecklistItem / CheckList。
        /// </summary>
        [HttpPost("approve")]
        public async Task<Result> Approve([FromBody] CheckListItemActionDto dto, CancellationToken ct)
        {
            if (dto == null) return Result.Fail("请求体不能为空");
            return await _dataSheetService.ApproveItemAsync(dto.ChecklistId, dto.CheckListItemId, ct);
        }

        /// <summary>
        /// Release：只允许 Approved → Released，并联动 ChecklistItem / CheckList。
        /// </summary>
        [HttpPost("release")]
        public async Task<Result> Release([FromBody] CheckListItemActionDto dto, CancellationToken ct)
        {
            if (dto == null) return Result.Fail("请求体不能为空");
            return await _dataSheetService.ReleaseItemAsync(dto.ChecklistId, dto.CheckListItemId, ct);
        }

        /// <summary>
        /// Reject：任意状态可拒绝，必须提供 reason，并联动 ChecklistItem / CheckList。
        /// </summary>
        [HttpPost("reject")]
        public async Task<Result> Reject([FromBody] CheckListItemActionDto dto, CancellationToken ct)
        {
            if (dto == null) return Result.Fail("请求体不能为空");
            return await _dataSheetService.RejectItemAsync(
                dto.ChecklistId, dto.CheckListItemId, dto.Reason, ct);
        }

    }
}

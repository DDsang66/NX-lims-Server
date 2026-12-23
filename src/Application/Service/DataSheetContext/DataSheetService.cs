using Mapster;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.DataSheetConetxt;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Repository.ParamEngineContext;
using NX_lims_Softlines_Command_System.src.Domain.Contract.Util;
using NX_lims_Softlines_Command_System.src.Domain.Share;
using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;
using NX_lims_Softlines_Command_System.src.Domain.Share.Interface;
using NX_lims_Softlines_Command_System.src.Infrastructure.TemplateEngine.WordTemplateAdapter;
using System.Text.Json;
using DataSheet = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetContext.DataSheet;
using DataSheetBatch = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.DataSheetBatchContext.DataSheetBatch;
using CheckListAggregate = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.CheckList;
using CheckListItemEntity = NX_lims_Softlines_Command_System.src.Domain.Aggregeates.CheckListContext.CheckListItem;

namespace NX_lims_Softlines_Command_System.src.Application.Service.DataSheetContext
{
    public class DataSheetService : IScopedDependency
    {
        private readonly ICheckListRepository _checkListRepository;
        private readonly IConditionPoolRepository _conditionPoolRepository;
        private readonly IFileStorageService _fileStorageService;
        private readonly DataSheetFillingEngine _dataSheetFillingEngine;
        private readonly ILogger<DataSheetService> _logger;
        private readonly IDataSheetBatchRepository _dataSheetBatchRepository;
        private readonly IDataSheetRepository _dataSheetRepository;
        private readonly IWebHostEnvironment _env;
        private readonly IUnitOfWork _unitOfWork;
        private readonly IDataSheetCalculator _dataSheetCalculator;
        private readonly ICheckListStatusSyncService _checkListStatusSyncService;

        public DataSheetService(
            IUnitOfWork unitOfWork,
            ICheckListRepository checkListRepository,
            IConditionPoolRepository conditionPoolRepository,
            DataSheetFillingEngine dataSheetFillingEngine,
            ILogger<DataSheetService> logger,
            IDataSheetRepository dataSheetRepository,
            IWebHostEnvironment env,
            IFileStorageService fileStorageService,
            IDataSheetBatchRepository dataSheetBatchRepository,
            IDataSheetCalculator dataSheetCalculator,
            ICheckListStatusSyncService checkListStatusSyncService)
        {
            _unitOfWork = unitOfWork;
            _env = env;
            _logger = logger;
            _fileStorageService = fileStorageService;
            _checkListRepository = checkListRepository;
            _conditionPoolRepository = conditionPoolRepository;
            _dataSheetFillingEngine = dataSheetFillingEngine;
            _dataSheetRepository = dataSheetRepository;
            _dataSheetBatchRepository = dataSheetBatchRepository;
            _dataSheetCalculator = dataSheetCalculator;
            _checkListStatusSyncService = checkListStatusSyncService;
        }

        /// <summary>
        /// 生成任务启动
        /// </summary>
        /// <param name="dto"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public async Task<Result<GenerateDataSheetTaskResult>> GenerateTaskStart(DataSheetGenerateDto dto, CancellationToken ct)
        {
            var checkListId = new CheckListId(dto.CheckListId);

            // 1. 校验 checklist
            var checklist = await _checkListRepository.GetByIdAsync(checkListId, ct)
                ?? throw new ArgumentException("CheckList not found");

            if (checklist.Status != CheckListStatus.InProgress)
                throw new ArgumentException("CheckList is not completed yet");

            // 2. 幂等：是否已有未失败的批次
            if (!dto.ForceRegenerate)
            {
                var existingBatch = await _dataSheetBatchRepository
                    .GetActiveByCheckListIdAsync(checkListId, ct);
                if (existingBatch != null)
                {
                    return Result<GenerateDataSheetTaskResult>.Ok(new GenerateDataSheetTaskResult(
                        existingBatch.Id.Value,
                        checklist.Id.Value,
                        existingBatch.Total));
                }
            }

            // 3. 模板 URL 由生成阶段决定: DataSheetGenerateWorker 会按完整 runtimeConditions
            //    选出模板(DataSheetModel.TemplateUrl)后经 DataSheet.BindTemplate 回写。
            //    此处不再硬编码 —— 原值既不符合 Template.BuildFileName 的命名约定(缺前导 /、
            //    缺 _v{n}_{时间戳}), 盘上也没有同名文件, 一旦被 CopyTemplate 真正使用即为必现故障。
            var contactTemplateUrl = string.Empty;

            // 4. 创建批次
            var batch = DataSheetBatch.Create(
                checkListId,
                checklist.OderId!,
                checklist.Items.Count,
                contactTemplateUrl);

            await _dataSheetBatchRepository.AddAsync(batch, ct);

            // 5. 按项目拆 N 个初始占位 PENDING datasheet
            foreach (var item in checklist.Items)
            {
                var ds = DataSheet.Create(
                    checklist.Id,
                    null,
                    contactTemplateUrl,
                    DataSheetStatus.Pending,
                    checklist.OderId!,
                    item.TestItemId!,
                    batch.Id,
                    0);

                await _dataSheetRepository.AddAsync(ds, ct);
            }

            await _unitOfWork.SaveChangesAsync(ct);

            // ★ 不再在这里生成、不再推送
            return Result<GenerateDataSheetTaskResult>.Ok(new GenerateDataSheetTaskResult(
                batch.Id.Value,
                checklist.Id.Value,
                checklist.Items.Count));
        }

        /// <summary>
        /// 单条重试：把失败的 datasheet 重置为 Pending
        /// </summary>
        public async Task<Result> RetryAsync(Guid dataSheetId, CancellationToken ct)
        {
            var ds = await _dataSheetRepository.GetByIdAsync(new DataSheetId(dataSheetId), ct);
            if (ds == null)
                return Result.Fail("Datasheet 不存在");

            if (ds.Status != DataSheetStatus.Failed)
                return Result.Fail($"只有失败的任务才能重试，当前状态: {ds.Status}");

            try
            {
                ds.MarkPending();
            }
            catch (InvalidOperationException ex)
            {
                return Result.Fail(ex.Message);
            }

            await _dataSheetRepository.UpdateAsync(ds, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return Result.Ok();
        }

        /// <summary>
        /// 批量重试：把失败的 datasheet 重置为 Pending
        /// </summary>
        /// <param name="checkListId"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        public async Task<Result> RetryBatchAsync(CheckListId checkListId, CancellationToken ct)
        {
            await using var transaction = await _unitOfWork.BeginTransactionAsync(ct);
            try
            {
                var affected = await _dataSheetRepository.BulkMarkPendingAsync(checkListId, ct);

                if (affected == 0)
                {
                    await transaction.RollbackAsync(ct);
                    return Result.Fail("该 checklist 下没有失败的任务");
                }

                await transaction.CommitAsync(ct);
                return Result.Ok();
            }
            catch
            {
                await transaction.RollbackAsync(ct);
                throw;
            }
        }

        /// <summary>
        /// 接收回调
        /// </summary>
        /// <returns></returns>
        public async Task SaveFromOnlyOffice(string datasheetId, string url, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(datasheetId))
                throw new ArgumentException("datasheetId 不能为空", nameof(datasheetId));

            if (string.IsNullOrWhiteSpace(url))
                throw new ArgumentException("ONLYOFFICE url 不能为空", nameof(url));

            // 1. 查 datasheet 记录
            var datasheet = await _dataSheetRepository.GetByIdAsync(new DataSheetId(Guid.Parse(datasheetId)), ct)
                ?? throw new InvalidOperationException($"Datasheet {datasheetId} 不存在");

            // Done（Completed/Approved/Released）后编辑器为只读，后端兜底：
            // 迟到的保存回调不得把状态改回 InProgress，也不覆盖已完成文件
            if (datasheet.Status is DataSheetStatus.Completed
                or DataSheetStatus.Approved
                or DataSheetStatus.Released)
            {
                _logger.LogWarning(
                    "忽略已完成/已审核/已发布数据单的 ONLYOFFICE 保存回调: datasheetId={DatasheetId}, status={Status}",
                    datasheetId, datasheet.Status);
                return;
            }

            if (string.IsNullOrWhiteSpace(datasheet.Url))
                throw new InvalidOperationException($"Datasheet {datasheetId} 没有 Url 字段");

            // ★ 2. 幂等：同一 callback url 重复推送直接跳过，避免同一份文件被重复下载落盘，
            // 以及 EditorVersion 被重复 +1（前端靠版本变化判断保存成功，重复 +1 会误导判断）
            //if (!string.IsNullOrEmpty(datasheet.LastCallbackUrl)
            //    && string.Equals(datasheet.LastCallbackUrl, url, StringComparison.Ordinal))
            //{
            //    _logger.LogInformation(
            //        "重复的 ONLYOFFICE 回调，跳过。datasheetId={DatasheetId}, url={Url}",
            //        datasheetId, url);
            //    return;
            //}

            // 3. 从 ONLYOFFICE 下载最新 docx
            using var httpClient = new HttpClient();
            httpClient.Timeout = TimeSpan.FromMinutes(2);

            byte[] fileBytes;
            try
            {
                fileBytes = await httpClient.GetByteArrayAsync(url, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "从 ONLYOFFICE 下载文件失败: {Url}", url);
                throw;
            }

            if (fileBytes == null || fileBytes.Length == 0)
                throw new InvalidOperationException("下载的文件为空");

            // 4. 拼出原文件物理路径
            var relativePath = datasheet.Url
                .Replace('\\', '/')
                .TrimStart('/');

            if (relativePath.Contains(".."))
                throw new InvalidOperationException("非法的文件路径");

            var physicalPath = Path.Combine(
                _env.WebRootPath,
                relativePath.Replace('/', Path.DirectorySeparatorChar)
            );

            // 5. 覆盖写入原文件
            var directory = Path.GetDirectoryName(physicalPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await File.WriteAllBytesAsync(physicalPath, fileBytes, ct);

            // ★ 6. 写盘成功后才更新元数据（顺序不能颠倒）
            datasheet.MarkSaved(url);   // 保留你原有的领域方法

            await _dataSheetRepository.UpdateAsync(datasheet, ct);

            await _unitOfWork.SaveChangesAsync(ct);

            _logger.LogInformation(
                "ONLYOFFICE 保存成功: datasheetId={DatasheetId}, 路径={Path}, 大小={Size} bytes, 版本={Version}, 时间={Time}",
                datasheetId, physicalPath, fileBytes.Length, datasheet.EditorVersion, datasheet.UpdateTime);
        }

        /// <summary>
        /// 对数据单执行自动计算，并把结果覆盖写回原 docx。
        /// 同步完成：成功返回时文件已落盘、EditorVersion 已递增；状态保持不变。
        /// </summary>
        /// <param name="datasheetId">数据单 ID。</param>
        /// <param name="ct">取消令牌。</param>
        public async Task<Result> CalculateAsync(Guid datasheetId, CancellationToken ct)
        {
            if (datasheetId == Guid.Empty)
                return Result.Fail("datasheetId 无效");

            var datasheet = await _dataSheetRepository.GetByIdAsync(new DataSheetId(datasheetId), ct);
            if (datasheet == null)
                return Result.Fail("Datasheet 不存在");

            if (datasheet.Status == DataSheetStatus.Completed)
                return Result.Fail("该数据单已完成，不能重新计算");
            if (datasheet.Status is DataSheetStatus.Approved or DataSheetStatus.Released)
                return Result.Fail("已审核/已发布的数据单不能重新计算");

            if (string.IsNullOrWhiteSpace(datasheet.Url))
                return Result.Fail("数据单没有可计算的文件路径");

            if (!TryResolveWebRootPath(datasheet.Url, out var physicalPath, out var pathError))
                return Result.Fail(pathError);

            if (!File.Exists(physicalPath))
                return Result.Fail("数据单文件不存在");

            var directory = Path.GetDirectoryName(physicalPath);
            if (string.IsNullOrWhiteSpace(directory))
                return Result.Fail("数据单文件路径无效");

            // 计算在临时副本上进行，成功后再替换原文件，保证异常时原文件不被半写入损坏
            var tempPath = Path.Combine(
                directory,
                $"{Path.GetFileNameWithoutExtension(physicalPath)}.calc-{Guid.NewGuid():N}{Path.GetExtension(physicalPath)}");

            try
            {
                Directory.CreateDirectory(directory);
                File.Copy(physicalPath, tempPath, overwrite: false);

                var context = new DataSheetCalculationContext(
                    datasheetId,
                    datasheet.ReportNumber,
                    datasheet.TestItemId.Value,
                    datasheet.ModelKey,
                    ResolveTemplateUrl(datasheet));

                await _dataSheetCalculator.CalculateAsync(tempPath, context, ct);

                if (!File.Exists(tempPath))
                    return Result.Fail("计算未产出结果文件");

                // 覆盖回原物理路径（与 OnlyOffice 回调同一路径）
                File.Move(tempPath, physicalPath, overwrite: true);

                // ★ 写盘成功后才更新元数据（顺序与 SaveFromOnlyOffice 一致）
                datasheet.MarkCalculated();
                await _dataSheetRepository.UpdateAsync(datasheet, ct);
                await _unitOfWork.SaveChangesAsync(ct);

                _logger.LogInformation(
                    "数据单自动计算成功: datasheetId={DatasheetId}, 路径={Path}, 版本={Version}, 时间={Time}",
                    datasheetId, physicalPath, datasheet.EditorVersion, datasheet.UpdateTime);

                return Result.Ok();
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDeleteFile(tempPath);
                throw;
            }
            catch (Exception ex)
            {
                TryDeleteFile(tempPath);
                _logger.LogError(ex, "数据单自动计算失败: datasheetId={DatasheetId}, 路径={Path}", datasheetId, physicalPath);
                return Result.Fail($"计算失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 取得数据单实际使用的模板 URL：优先 ContactTemplateUrl，历史数据为空时回退 ModelSnapshot.TemplateUrl。
        /// </summary>
        private static string? ResolveTemplateUrl(DataSheet datasheet)
        {
            if (!string.IsNullOrWhiteSpace(datasheet.ContactTemplateUrl))
                return datasheet.ContactTemplateUrl;

            if (string.IsNullOrWhiteSpace(datasheet.ModelSnapshot))
                return null;

            try
            {
                var model = JsonSerializer.Deserialize<DataSheetModel>(datasheet.ModelSnapshot);
                return string.IsNullOrWhiteSpace(model?.TemplateUrl) ? null : model.TemplateUrl;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        /// <summary>
        /// 把相对 WebRoot 的 url 解析为物理路径，并做路径越界保护。
        /// </summary>
        private bool TryResolveWebRootPath(string url, out string physicalPath, out string error)
        {
            physicalPath = string.Empty;
            error = string.Empty;

            var relativePath = url.Replace('\\', '/').TrimStart('/');
            if (string.IsNullOrWhiteSpace(relativePath))
            {
                error = "数据单文件路径无效";
                return false;
            }

            var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Any(s => s == ".."))
            {
                error = "非法的文件路径";
                return false;
            }

            try
            {
                var webRootFull = Path.GetFullPath(_env.WebRootPath);
                var candidate = Path.Combine(
                    webRootFull,
                    relativePath.Replace('/', Path.DirectorySeparatorChar));
                var fullPath = Path.GetFullPath(candidate);

                var webRootPrefix = webRootFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                if (!fullPath.StartsWith(webRootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    error = "非法的文件路径";
                    return false;
                }

                physicalPath = fullPath;
                return true;
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = "数据单文件路径无效";
                return false;
            }
        }

        private static void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // 清理临时文件失败不掩盖原始异常/结果
            }
        }

        /// <summary>
        /// 进入 Checklist 时批量开始：只把 Created 流转为 InProgress（幂等，不改版本/更新时间），
        /// 返回该 Checklist 下最新完整列表。
        /// </summary>
        public async Task<Result<List<DataSheetResponseDto>>> StartAsync(Guid checkListId, CancellationToken ct)
        {
            if (checkListId == Guid.Empty)
                return Result<List<DataSheetResponseDto>>.Fail("checkListId 无效");

            try
            {
                await _dataSheetRepository.StartByCheckListIdAsync(new CheckListId(checkListId), ct);

                var dataSheetList = await _dataSheetRepository
                    .GetByCheckListIdAsync(new CheckListId(checkListId), ct);

                var dto = dataSheetList.Adapt<List<DataSheetResponseDto>>();

                return Result<List<DataSheetResponseDto>>.Ok(dto);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "开始数据单处理失败: checkListId={CheckListId}", checkListId);
                return Result<List<DataSheetResponseDto>>.Fail($"开始处理失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 标记为完成：只允许 InProgress → Completed
        /// </summary>
        /// <param name="datasheetId"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        public async Task<Result> MarkDone(Guid datasheetId, CancellationToken ct)
        {
            if (datasheetId == Guid.Empty)
                return Result.Fail("datasheetId 无效");

            var datasheet = await _dataSheetRepository.GetByIdAsync(new DataSheetId(datasheetId), ct);
            if (datasheet == null)
                return Result.Fail("Datasheet 不存在");

            if (datasheet.Status != DataSheetStatus.InProgress)
                return Result.Fail($"只有进行中的数据单才能标记完成，当前状态: {datasheet.Status}");

            datasheet.MarkDone();

            await _dataSheetRepository.UpdateAsync(datasheet, ct);

            await _unitOfWork.SaveChangesAsync(ct);

            // 同步联级更新 ChecklistItem / CheckList 状态
            await _checkListStatusSyncService.SyncFromDataSheetsAsync(
                datasheet.CheckListId, datasheet.TestItemId.Value, ct);

            return Result.Ok();
        }

        /// <summary>
        /// 撤回 Done：只允许 Completed → InProgress，版本号 +1，并触发 ChecklistItem 状态回退。
        /// Approved/Released 拒绝。
        /// </summary>
        public async Task<Result> ReopenAsync(Guid datasheetId, CancellationToken ct)
        {
            if (datasheetId == Guid.Empty)
                return Result.Fail("datasheetId 无效");

            var datasheet = await _dataSheetRepository.GetByIdAsync(new DataSheetId(datasheetId), ct);
            if (datasheet == null)
                return Result.Fail("Datasheet 不存在");

            if (datasheet.Status is DataSheetStatus.Approved or DataSheetStatus.Released)
                return Result.Fail("已审核/已发布的数据单不能撤回");

            if (datasheet.Status != DataSheetStatus.Completed)
                return Result.Fail("只有已完成的数据单才能撤回");

            try
            {
                datasheet.Reopen();

                await _dataSheetRepository.UpdateAsync(datasheet, ct);
                await _unitOfWork.SaveChangesAsync(ct);

                await _checkListStatusSyncService.SyncFromDataSheetsAsync(
                    datasheet.CheckListId, datasheet.TestItemId.Value, ct);

                _logger.LogInformation(
                    "数据单已撤回 Done: datasheetId={DatasheetId}, 版本={Version}",
                    datasheetId, datasheet.EditorVersion);

                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "撤回数据单失败: datasheetId={DatasheetId}", datasheetId);
                return Result.Fail($"撤回失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 审批通过某个 ChecklistItem 下的全部 DataSheet：
        /// 只允许所有 DataSheet 都为 Completed → Approved。
        /// </summary>
        public async Task<Result> ApproveItemAsync(Guid checkListId, Guid checkListItemId, CancellationToken ct)
        {
            var (checklist, item, sheets, error) = await ResolveItemTargetsAsync(checkListId, checkListItemId, ct);
            if (error != null) return Result.Fail(error);

            if (sheets.Any(s => s.Status != DataSheetStatus.Completed))
                return Result.Fail("只有已完成的数据单才能批准");

            try
            {
                foreach (var sheet in sheets)
                {
                    sheet.MarkApproved();
                    await _dataSheetRepository.UpdateAsync(sheet, ct);
                }

                await _unitOfWork.SaveChangesAsync(ct);
                await _checkListStatusSyncService.SyncFromDataSheetsAsync(
                    checklist!.Id, item!.TestItemId!.Value, ct);

                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "审批数据单失败: checkListId={CheckListId}, itemId={ItemId}", checkListId, checkListItemId);
                return Result.Fail($"批准失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 发布某个 ChecklistItem 下的全部 DataSheet：
        /// 只允许所有 DataSheet 都为 Approved → Released。
        /// </summary>
        public async Task<Result> ReleaseItemAsync(Guid checkListId, Guid checkListItemId, CancellationToken ct)
        {
            var (checklist, item, sheets, error) = await ResolveItemTargetsAsync(checkListId, checkListItemId, ct);
            if (error != null) return Result.Fail(error);

            if (sheets.Any(s => s.Status != DataSheetStatus.Approved))
                return Result.Fail("只有已批准的数据单才能发布");

            try
            {
                foreach (var sheet in sheets)
                {
                    sheet.MarkReleased();
                    await _dataSheetRepository.UpdateAsync(sheet, ct);
                }

                await _unitOfWork.SaveChangesAsync(ct);
                await _checkListStatusSyncService.SyncFromDataSheetsAsync(
                    checklist!.Id, item!.TestItemId!.Value, ct);

                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "发布数据单失败: checkListId={CheckListId}, itemId={ItemId}", checkListId, checkListItemId);
                return Result.Fail($"发布失败: {ex.Message}");
            }
        }

        /// <summary>
        /// 拒绝某个 ChecklistItem 下的全部 DataSheet：任意状态均可拒绝，必须提供原因。
        /// </summary>
        public async Task<Result> RejectItemAsync(
            Guid checkListId,
            Guid checkListItemId,
            string? reason,
            CancellationToken ct)
        {
            var (checklist, item, sheets, error) = await ResolveItemTargetsAsync(checkListId, checkListItemId, ct);
            if (error != null) return Result.Fail(error);

            if (string.IsNullOrWhiteSpace(reason))
                return Result.Fail("拒绝原因不能为空");

            try
            {
                var trimmedReason = reason.Trim();
                foreach (var sheet in sheets)
                {
                    sheet.MarkRejected(trimmedReason);
                    await _dataSheetRepository.UpdateAsync(sheet, ct);
                }

                await _unitOfWork.SaveChangesAsync(ct);
                await _checkListStatusSyncService.SyncFromDataSheetsAsync(
                    checklist!.Id, item!.TestItemId!.Value, ct);

                return Result.Ok();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "拒绝数据单失败: checkListId={CheckListId}, itemId={ItemId}", checkListId, checkListItemId);
                return Result.Fail($"拒绝失败: {ex.Message}");
            }
        }

        private async Task<(CheckListAggregate? Checklist, CheckListItemEntity? Item, List<DataSheet> Sheets, string? Error)>
            ResolveItemTargetsAsync(Guid checkListId, Guid checkListItemId, CancellationToken ct)
        {
            if (checkListId == Guid.Empty)
                return (null, null, new List<DataSheet>(), "checkListId 无效");
            if (checkListItemId == Guid.Empty)
                return (null, null, new List<DataSheet>(), "checkListItemId 无效");

            var checklist = await _checkListRepository.GetByIdAsync(new CheckListId(checkListId), ct);
            if (checklist == null)
                return (null, null, new List<DataSheet>(), "CheckList 不存在");

            var item = checklist.Items.FirstOrDefault(i => i.Id == checkListItemId);
            if (item == null)
                return (null, null, new List<DataSheet>(), "ChecklistItem 不存在");

            if (item.TestItemId == null)
                return (null, null, new List<DataSheet>(), "ChecklistItem 缺少 TestItemId");

            var allSheets = await _dataSheetRepository.GetByCheckListIdAsync(new CheckListId(checkListId), ct);
            var sheets = allSheets
                .Where(s => string.Equals(s.TestItemId.Value, item.TestItemId.Value, StringComparison.Ordinal))
                .ToList();

            if (sheets.Count == 0)
                return (null, null, new List<DataSheet>(), "该检测项下没有 DataSheet");

            return (checklist, item, sheets, null);
        }

        /// <summary>
        /// 标记为已审核
        /// </summary>
        /// <param name="datasheetId"></param>
        /// <param name="url"></param>
        /// <param name="ct"></param>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<Result> MarkApproved(string datasheetId, string url, CancellationToken ct)
        {
            var datasheet = await _dataSheetRepository.GetByIdAsync(new DataSheetId(Guid.Parse(datasheetId)), ct)
                ?? throw new InvalidOperationException($"Datasheet {datasheetId} 不存在");

            datasheet.MarkApproved();

            await _dataSheetRepository.UpdateAsync(datasheet, ct);

            await _unitOfWork.SaveChangesAsync(ct);

            return Result.Ok();
        }
    }
}

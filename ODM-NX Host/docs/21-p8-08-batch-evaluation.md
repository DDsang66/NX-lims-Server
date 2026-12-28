# 21 P8-08 批量求值协议实现

对应阶段：**Phase 8 / P8-08（已确认并实现）**。
相关文档：`docs/08-phase8-candidate-backlog.md`、`docs/17-evaluation-run-persistence.md`、`docs/18-host-exchange-protocol.md`、`docs/20-evaluation-input-contract.md`。

## 1. 定位与边界

P8-08 是 P8-07 单条外部交换协议之上的**薄批量信封**，不是新的 Host 领域概念：

- **不进入 Core**：不改 AST、条件求值或三态逻辑。
- **不进入 Host Domain**：不新增聚合根/值对象，不表达“测点/CheckList”。
- **不建表**：每个成功/NA 条目仍由 P8-06 `IEvaluationRunService` 独立写入一条 `evaluation_runs`；批次本身不落库。
- **不共享上下文**：v1 不允许批次级共享 `Inputs`、套餐选择或能力选择；每个条目提供完整的 P8-07 单条请求。
- **不新增 HTTP**：仅提供进程内服务、DTO、JSON 编解码与 Schema。

外部测点（Test Point / Specimen / Sample）与检测单仍由外层协调：外层按测点组织单条或批量 `EvaluationRequest`，Host 只处理单次计算上下文。

## 2. 契约与版本

- 批量协议版本：`HostEvaluationBatchContract.CurrentVersion = "1.0"`。
- 独立 Schema：`contracts/host-evaluation-batch.v1.schema.json`。
- 每个条目的 `request` 与成功条目 `data`、错误 `error` 直接复用 P8-07 `host-evaluation-exchange.v1.schema.json` 中的 `evaluationRequest` / `result` / `error` 定义，避免复制字段造成漂移。
- 版本轴独立：批量协议版本与单条 Exchange 版本、Core contract 版本、规则集 schemaVersion、运行记录 recordVersion 互不替代。

### 2.1 请求

```json
{
  "contractVersion": "1.0",
  "items": [
    {
      "itemKey": "TP-A/PFO_008",
      "request": {
        "contractVersion": "1.0",
        "testItemId": "PFO_008",
        "standardIds": ["12945-1"],
        "buyerId": "SFL_NGB_10001",
        "packageSelections": [{ "packageId": "PKG-KNIT", "lineId": "L-K" }],
        "inputs": { "BuyerCode": "SFL_NGB_10001" }
      }
    }
  ]
}
```

- `itemKey` 必填、批内唯一（忽略大小写），用于关联逐项结果。
- 条目顺序即执行顺序与返回顺序。
- 每个条目内部仍需满足 P8-07 单条契约（包括内层 `contractVersion = "1.0"` 与合法 `traceLevel`）。

### 2.2 成功响应信封

外层 `success = true` 表示**批次被 Host 正常受理**，不代表所有条目都成功；逐项结论在 `data.items[]` 中。

```json
{
  "contractVersion": "1.0",
  "success": true,
  "data": {
    "batchId": "…",
    "summary": {
      "total": 2,
      "succeeded": 1,
      "failed": 1,
      "requiresManualReview": 0
    },
    "items": [
      {
        "itemKey": "ok",
        "success": true,
        "data": { "runId": "…", "outcome": "Completed" }
      },
      {
        "itemKey": "missing",
        "success": false,
        "error": { "code": "HOST_NOT_FOUND", "message": "…", "details": [] }
      }
    ],
    "evaluatedAtUtc": "2026-12-25T09:00:00Z"
  }
}
```

- 成功条目仅输出 `data`（不输出 `error: null`）；失败条目仅输出 `error`（不输出 `data: null`）。
- `summary.succeeded` 包含“正常返回结果但 `Validation.RequiresManualReview = true`”的条目；这类条目另计入 `summary.requiresManualReview`。
- `batchId` 仅用于日志/外部关联，不落库；每个成功条目的 `data.runId` 对应一条真实 `evaluation_runs` 记录。

### 2.3 失败响应信封

仅批次级错误使用外层失败信封：

```json
{
  "contractVersion": "1.0",
  "success": false,
  "error": {
    "code": "HOST_INVALID_REQUEST",
    "message": "Evaluation batch must contain at least one item.",
    "details": []
  }
}
```

## 3. 执行语义

实现：`EvaluationBatchService : IEvaluationBatchService`。

1. 校验批次信封：请求非空、外层 `contractVersion = "1.0"`、`items` 非空、条目数不超过 `EvaluationBatchOptions.MaxItems`（默认 100）、每个条目非空且 `itemKey` 非空白、批内 `itemKey` 不重复。
2. 按请求顺序逐个执行；每个条目调用 `EvaluationExchangeJson.ToInternalRequest` 校验 P8-07 请求，再调用 `IEvaluationRunService.EvaluateAndStoreAsync`。
3. **单条隔离**：
   - 内层请求非法（如内层版本错误、`traceLevel` 非法）→ 该条目 `success: false`，不阻断后续条目；
   - 单条求值失败（如 TestItem/Standard/Buyer 不存在、套餐冲突、缺失提供者）→ 该条目 `success: false`；
   - 单条执行抛出非取消的未预期异常 → 该条目 `HOST_INTERNAL_ERROR`，不阻断后续条目；
   - 调用方取消 → 立即抛出 `OperationCanceledException`。
4. 单条成功包含 `Validation.Status = NeedsManualReview` 时，条目仍为 `success: true`（运行结果正常返回），计入 `succeeded` 与 `requiresManualReview`。
5. 批次级校验失败发生在任何条目执行之前，不写 `evaluation_runs`。

## 4. 代码落点

| 文件 | 说明 |
|---|---|
| `src/OdmNx.Host.Application/Exchange/EvaluationBatchDtos.cs` | 协议版本常量、请求/逐项结果/汇总/成功与失败信封 DTO |
| `src/OdmNx.Host.Application/Exchange/EvaluationBatchJson.cs` | 批量请求/响应 JSON 编解码与 `contractVersion` 校验，复用 P8-07 JSON 选项 |
| `src/OdmNx.Host.Application/Contracts/EvaluationBatchOptions.cs` | `MaxItems`（默认 100） |
| `src/OdmNx.Host.Application/Interfaces/IEvaluationBatchService.cs` | 批量求值应用服务端口 |
| `src/OdmNx.Host.Application/Services/EvaluationBatchService.cs` | 批次信封校验、顺序执行、单条隔离与汇总 |
| `src/OdmNx.Host.Application/Extensions/HostApplicationServiceCollectionExtensions.cs` | 注册 `EvaluationBatchOptions` 与 `IEvaluationBatchService` |
| `contracts/host-evaluation-batch.v1.schema.json` | 批量协议 v1 Schema，复用 Exchange v1 的 request/result/error 定义 |

## 5. 测试

`tests/OdmNx.Host.Infrastructure.Tests/EvaluationBatchTests.cs`：

1. 混合成功/不存在/非法 traceLevel/缺失 request 的批次：顺序保持、逐项隔离、仅成功条目写入运行记录；
2. 手工评审条目计为成功并计入 `requiresManualReview`；
3. 空批次、版本错误、重复 `itemKey`、空白 `itemKey`、超 `MaxItems`、null 条目等批次级错误；
4. 批量请求 JSON round-trip、未知字段忽略、外层版本校验；
5. 成功/失败响应信封 round-trip，以及成功条目不带 `error: null`、失败条目不带 `data: null`。

当前四个测试工程共 **100** 个测试通过（Domain 24 / Authoring 6 / Application 12 / Infrastructure 58）。

## 6. 暂不实现 / 后续候选

- 批次级共享默认 `Inputs` / 套餐选择 / 能力选择（需要另行确认合并优先级与显式覆盖语义）；
- 批次并发执行或限流（当前顺序执行以保证顺序与 scoped `DbContext` / 运行记录写入安全）；
- 批量运行记录表或批次审计表；
- HTTP 批量端点（仍由外层或未来 transport 层提供）。

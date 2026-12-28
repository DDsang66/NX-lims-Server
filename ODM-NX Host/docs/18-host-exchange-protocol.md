# 18 Host 外部交换协议 v1（P8-07）

> 状态：**已实现（2026-12-25）**。本期只做协议契约、外部 DTO、映射/编解码与 JSON Schema，不新增 HTTP 项目。

## 1. 契约文件与版本

- JSON Schema：`contracts/host-evaluation-exchange.v1.schema.json`（Draft 2020-12）
- `contractVersion = "1.0"`；请求、成功响应、失败响应都携带该字段
- 版本轴相互独立：
  - Host 外部交换协议：`contractVersion = 1.0`
  - Core 交换协议：`evaluation-contract.v1`
  - 规则集 AST：`schemaVersion = 1.0`
  - 运行记录内部 JSON：`recordVersion = 1.0`

外部协议不暴露 Core AST 规则集与内部 EF 实体。

## 2. 信封形状

请求（直接为请求对象，带 `contractVersion`）：

```json
{
  "contractVersion": "1.0",
  "testItemId": "PILLING",
  "standardIds": ["ISO-12945-2"],
  "buyerId": "SFL_NGB_10001",
  "packageSelections": [],
  "inputs": { "WashRequired": true },
  "capabilitySelections": [],
  "applicabilityOverrides": [],
  "traceLevel": "Rules",
  "externalReference": "EXT-001"
}
```

成功响应：

```json
{
  "contractVersion": "1.0",
  "success": true,
  "data": { "runId": "...", "outcome": "Completed", "...": "..." }
}
```

失败响应：

```json
{
  "contractVersion": "1.0",
  "success": false,
  "error": { "code": "HOST_INVALID_REQUEST", "message": "...", "details": [] }
}
```

## 3. 外部 DTO 与编解码

位置：`src/OdmNx.Host.Application/Exchange/`

- `EvaluationExchangeRequestV1` / 嵌套 PackageSelection、CapabilitySelection、ApplicabilityOverride
- `EvaluationExchangeSuccessResponseV1` / `EvaluationExchangeErrorResponseV1` / `EvaluationExchangeErrorV1`
- `EvaluationExchangeResultV1` 及 Plan / Validation / Resolution / LayerExecution / RuleTrace 等外部投影
- `EvaluationExchangeMapper`：内部 `EvaluationRequest` / `EvaluationRunResult` ↔ 外部 DTO
- `EvaluationExchangeJson`：
  - `SerializeRequest` / `DeserializeRequest`
  - `SerializeSuccess` / `DeserializeSuccess`
  - `SerializeError` / `DeserializeError`
  - 校验 `contractVersion` 与 `traceLevel`（None / Rules）
  - Web camelCase、枚举字符串、`object` 值反序列化归一化
  - 请求未知字段默认忽略（Schema 中以 `additionalProperties: false` 记录规范形态）

## 4. 暴露范围

成功响应 `data` 暴露完整中性 `EvaluationRunResult` 投影：

- `runId / outcome / testItemId / standardIds / buyerId / evaluatedAtUtc / externalReference`
- `packageSelections` / `applicabilityDecisions`（P8-12 增加可选覆盖审计字段 `authorizedBy / authorizationMethod / authorizedAtUtc`，保留原 `authorizationReference / overriddenDecision` 链；详见 `docs/22-p8-12-na-authorization.md`）
- `plan`（层、依赖、需求、`sourcePriority`、`sealedParameters`、`hiddenConditionParameters`、`capabilityProviderDecisions`）
- `parameters`
- `validation`（需求项、参数定义约束、SourceConflicts）
- `parameterResolutions`（`isSealed / isSelected / rejectionReason / sourcePriority / isEligibleAsCondition`）
- `layerExecutions`（含 `RuleTraces`，由请求 `traceLevel` 控制；`ConditionResult` 以字符串 `"False"/"True"/"Unknown"` 输出）
- `diagnostics`

## 5. 错误与兼容约定

- 错误码沿用 `HostErrorCodes`：`HOST_INVALID_REQUEST / HOST_NOT_FOUND / HOST_DOMAIN_RULE_VIOLATION / HOST_CONFIGURATION_CONFLICT / HOST_MISSING_PRODUCER / HOST_INTERNAL_ERROR`
- 诊断/原因码保持字符串稳定值；客户端需容忍未来 v1 内新增枚举值或诊断码
- v1 内新增可选字段不破坏旧调用方；请求反序列化忽略未知字段
- 不提供 HTTP 端点；由现有 Web 宿主/组合根或未来 Host HTTP 入口复用本协议层

## 6. 测试

`EvaluationRunPersistenceTests` 增加：

- 请求完整字段往返（Package/Capability/ApplicabilityOverrides/Inputs 嵌套对象），未知字段忽略；
- contractVersion 错误、traceLevel 错误返回 `HOST_INVALID_REQUEST`；
- 完整成功响应往返：Plan/Layer/Requirement/Validation/Resolution/LayerExecution/RuleTrace；
- 错误响应往返（code/message/details）。
- 批量求值协议 v1 独立定义在 `contracts/host-evaluation-batch.v1.schema.json`，复用本协议的请求/结果/错误定义；语义见 `docs/21-p8-08-batch-evaluation.md`。
- P8-12 仅向 v1 `applicabilityDecision` 追加可选审计字段（`authorizedBy / authorizationMethod / authorizedAtUtc`），不修改 `contractVersion`，旧调用方可忽略新字段。

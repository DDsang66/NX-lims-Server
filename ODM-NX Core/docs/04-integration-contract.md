# ODM / 宿主集成契约

对应正式 Schema：`contracts/evaluation-contract.v1.json`。
对应代码入口：`src/ParamEngine.Application/Contracts/IParamEngineRuntime.cs`。
请求/响应模型：`src/ParamEngine.Core/Evaluation/Models.cs`。
错误码与异常：`src/ParamEngine.Application/Contracts/ParamEngineErrorCodes.cs`。

## 1. 协议范围与接入形态

本协议是**计算交换协议（v1）**，只覆盖 Evaluate 计算面：

- 输入：条件字典 + 规则集版本定位（或 active）+ Trace 级别；
- 输出：参数结果 + 规则级 Trace；
- 错误：统一错误码、校验问题列表。

不在 v1 范围内（后续单独设计）：规则集 CRUD、发布/激活/回滚、字段/参数元数据（`ParamDefinition / ParamSchema`）、批量评估 API、逐节点解释 Trace。

接入形态：**进程内为主，HTTP 作为镜像**。

| 形态 | 说明 | 适用 |
|---|---|---|
| 进程内类库（主） | 宿主引用 `ParamEngine.Application` + `Infrastructure`，DI 注入 `IParamEngineRuntime` | 与 NX-lims/ODM 同进程、低延迟、首选 |
| 独立 API Host（镜像） | 运行 `ParamEngine.Api`，POST `/api/param-engine/evaluate` | 跨语言/跨进程、独立部署 |
| 两者并存 | 核心契约以进程内 DTO 为准，HTTP JSON 与同一份 Schema 一一对应 | 后续演进默认形态 |

规则集由 `IParamRuleSetProvider.GetAsync(version)` 获取：开发/回归使用 `JsonFileRuleSetProvider`；生产实现数据库 provider 读取 `param_engine.rule_set_versions`。

## 2. 版本轴

协议中存在三个相互独立、不可混用的版本：

| 版本轴 | 含义 | 当前值 | 变更规则 |
|---|---|---|---|
| 交换协议版本 | 请求/响应/错误 JSON 结构与语义 | `v1`（`evaluation-contract.v1.json`） | 破坏性变更升 v2；v1 路由保留 |
| 表达式 `schemaVersion` | `RuleSetSnapshot` 内 AST JSON 版本 | `"1.0"` | AST 破坏性变更提升主版本并提供转换器 |
| `ruleSetVersion` | 已发布不可变规则集快照标识（如 `1.0.0`、`legacy-20261224-1`） | 由 provider 决定 | 每次发布生成新版本；不可原地修改 |

宿主应把响应回显的 `ruleSetVersion` 持久化到业务单据上，用于重放、审计与问题定位。

## 3. 进程内契约

```csharp
Task<ParamEvaluationResult> EvaluateAsync(
    ParamEvaluationRequest request,
    CancellationToken cancellationToken = default);
```

- 请求/响应 DTO 位于 `ParamEngine.Core.Evaluation`：`ParamEvaluationRequest`、`ParamEvaluationResult`、`RuleMatchTrace`。
- 计算是无跨调用状态的只读操作，不开启宿主事务。
- 取消：遵循 `CancellationToken`，取消时抛出 `OperationCanceledException`。
- 异常映射：

| 异常 | 错误码 | 说明 |
|---|---|---|
| `ArgumentNullException` / 非法参数 | `REQUEST_INVALID` | 请求对象为空或字段非法 |
| `RuleSetNotFoundException`（`InvalidOperationException` 子类） | `RULE_SET_NOT_FOUND` | 指定版本或 active 规则集不存在 |
| `RuleSetValidationException` | `RULE_SET_VALIDATION_FAILED` | `Result.Issues` 含稳定错误码、RuleId、AST 路径 |
| 其他未预期异常 | `EVALUATION_FAILED` | 由外壳统一兜底并记录诊断信息 |

> 单条规则执行异常**不是协议错误**：按 v1 语义捕获、记录 Trace（`reasonCode = RULE_EXECUTION_FAILED`）并继续后续规则。

## 4. 计算请求

### 4.1 示例

```json
{
  "testItemId": "DIM_001",
  "standardIds": ["STD-001"],
  "conditions": {
    "FiberDominantType": "Synthetic",
    "FiberContent": { "Polyester": 60 },
    "BuyerSpecified": true,
    "BuyerCode": "Mango"
  },
  "buyerCode": "Mango",
  "isIndividualTraveler": false,
  "ruleSetVersion": "1.0.0",
  "traceLevel": "Rules"
}
```

### 4.2 字段说明

| 字段 | 类型 | 必填 | 默认 | 说明 |
|---|---|---|---|---|
| `conditions` | object (path → value) | 是 | — | 计算输入条件字典 |
| `testItemId` | string | 否 | `""` | 不透明宿主标识，仅审计/关联 |
| `standardIds` | string[] | 否 | `[]` | 不透明宿主标识，仅审计/关联 |
| `buyerCode` | string? | 否 | `null` | 不透明宿主标识，仅审计/关联 |
| `isIndividualTraveler` | boolean | 否 | `false` | 不透明宿主元数据 |
| `ruleSetVersion` | string? | 否 | `null` | 指定已发布快照版本；`null` 表示 provider 的 active 版本 |
| `traceLevel` | `"None"` \| `"Rules"` | 否 | `"Rules"` | `Rules` 返回规则级 Trace；`None` 返回空 `ruleTraces` |

**规则选择边界**：Core **不**根据 `testItemId / standardIds / buyerCode / isIndividualTraveler` 筛选规则。由宿主 Adapter 或 provider 根据业务 scope（测试项/标准/买家/层级等）选出快照或版本，再传入 `ruleSetVersion`。

### 4.3 条件字典与值编码

- **字段路径**：点号访问嵌套对象（如 `FiberContent.Polyester`），键匹配大小写不敏感；同时支持嵌套 `Dictionary`、`IReadOnlyDictionary`、`JsonElement` 与非泛型字典。路径中不建议包含点号（虽然完整键优先匹配）；需要动态下标/键访问时在表达式内使用 `index` 节点。
- **缺失 vs null**：
  - 字典中不存在的键 → `Missing`（`IsMissing = true`，`Exists = false`）；
  - 键存在但值为 JSON `null` → `Resolved(null)`（`IsNull = true`，`IsEmpty = true`，`Exists = false`）；
  - 两者在规则语义上严格区分，宿主不要用 `null` 表示“没传字段”。
- **值类型**：
  - 支持 JSON 标量（string / number / boolean / null）、嵌套对象与数组；
  - 数值比较按 `decimal` 进行；输入可为 JSON number 或 invariant 数值字符串（如 `"60"`）；
  - 布尔识别 `true/false` 及对应字符串；
  - 日期输入推荐 ISO-8601 字符串（`yyyy-MM-dd` 或 `yyyy-MM-ddTHH:mm:ss[.fff][Z|±hh:mm]`）；需要严格格式时在规则内使用 `todate(value, format)`；
  - `DateTimeOffset` 在 Core 内统一转为 UTC 参与比较，原偏移量不保留。
- **输出值规范**：Core 返回前会把 `JsonElement` 归一化为普通 CLR 值（字符串/数值/布尔/字典/列表），HTTP JSON 中保持同构结构。

### 4.4 规模建议

- HTTP 请求体大小、集合元素数量由宿主/网关限制（Core 不强制集合上限）；
- 规则侧有静态限制：单规则 AST 深度默认 32、节点数默认 2000、动作数默认 100（可通过注入自定义 `RuleSetValidator` 调整）；
- 正则匹配 100ms 超时，避免灾难性回溯。

## 5. 计算响应

### 5.1 示例

```json
{
  "ruleSetVersion": "1.0.0",
  "parameters": {
    "FiberType": "Synthetic",
    "BuyerCode": "Mango"
  },
  "ruleTraces": [
    {
      "ruleId": "R-FIBER-001",
      "paramName": "FiberType",
      "priority": 10,
      "conditionResult": "True",
      "matched": true,
      "assignedParameters": ["FiberType"],
      "warnings": [],
      "reasonCode": "MATCHED",
      "reason": "Condition matched."
    }
  ]
}
```

### 5.2 字段说明

| 字段 | 类型 | 说明 |
|---|---|---|
| `ruleSetVersion` | string | 实际参与计算的快照版本 |
| `parameters` | object | 规则写入的参数；键在进程内字典中大小写不敏感 |
| `ruleTraces` | array | 规则级 Trace；`traceLevel = "None"` 时为空数组 |

`ruleTraces[]`：

| 字段 | 说明 |
|---|---|
| `ruleId` / `paramName` / `priority` | 规则标识与主参数名 |
| `conditionResult` | 字符串枚举：`"True"` / `"False"` / `"Unknown"` |
| `matched` | 条件是否为 `True`（执行了动作） |
| `assignedParameters` | 本规则本次实际写入的参数名 |
| `warnings` | 必填赋值缺失、默认回退、空目标参数等非致命告警 |
| `reasonCode` | 稳定原因码：`MATCHED` / `NOT_MATCHED` / `UNKNOWN` / `RULE_EXECUTION_FAILED` |
| `reason` | 人类可读诊断文本，**不可用于业务判断** |

### 5.3 执行语义要点

- 只执行 `isActive = true` 的规则，按 `priority` 升序、`ruleId` 升序稳定排序；
- 条件必须为 `True` 才执行动作；`Unknown` 不命中，但 `reasonCode` 与 `conditionResult` 可区分；
- `stopOnMatch = true` 命中后全局停止本快照；
- 动作按数组顺序执行，同一规则内后续动作可通过字段表达式读取前面动作写入的参数；不会回流到后续规则条件上下文；
- 多条规则写同一参数时按执行顺序后写覆盖前写（v1 固定语义）；
- 单条规则抛异常会被隔离并记录 `RULE_EXECUTION_FAILED` Trace，继续执行后续规则；
- `traceLevel = "None"` 只影响返回的 `ruleTraces`，参数结果与 `Rules` 级完全一致；规则失败仍通过 Telemetry Port 暴露。

## 6. 错误契约

HTTP / 跨进程错误响应统一结构：

```json
{
  "error": {
    "code": "RULE_SET_VALIDATION_FAILED",
    "message": "Rule set validation failed: ...",
    "issues": [
      {
        "code": "function.unknown",
        "message": "Unknown function 'foo'.",
        "ruleId": "R-FIBER-001",
        "path": "rules[0].condition.left"
      }
    ],
    "traceId": "optional-correlation-id"
  }
}
```

| `code` | 建议 HTTP 状态 | 触发条件 |
|---|---|---|
| `REQUEST_INVALID` | 400 | 请求体无法解析、缺少 `conditions`、字段类型非法 |
| `RULE_SET_NOT_FOUND` | 404 | 指定版本或 active 规则集不存在 |
| `RULE_SET_VALIDATION_FAILED` | 422 | 快照静态校验失败，`issues` 必填 |
| `EVALUATION_FAILED` | 500 | 未预期内部错误 |

错误响应本身不包含 `parameters` 或 `ruleTraces`；宿主不得把失败当作“空结果成功”处理。

## 7. 调用流程与宿主职责

宿主（NX-lims 或 ODM）负责：

1. 按业务 scope 选择规则集版本（或使用 active），从 Checklist/TestItem/Standard/Buyer 等聚合组装 `conditions`；
2. 调用 `IParamEngineRuntime.EvaluateAsync` 或 HTTP 镜像；
3. 将 `parameters` 写回宿主参数集（ParamSet）并持久化；
4. 保存响应中的 `ruleSetVersion` 与按需保存 `ruleTraces`；
5. 将 `Unknown` / 未命中 / `warnings` 呈现给业务人员，不要自动当成空值；
6. 多轮/分层调度、规则间结果回流、回退开关由宿主编排：把上一轮 `parameters` 合并进下一轮 `conditions`，并保持同一 `ruleSetVersion`。

模块负责：

- 规则集加载（按版本）；
- 静态校验与表达式求值；
- 规则排序、动作执行、参数与 Trace 生成；
- 返回确定性结果；
- 不访问宿主表、不依赖宿主 EF 实体、不读取系统时钟/随机数。

### 7.1 NX-lims 宿主 Adapter 参考实现

落地位置（宿主工程 `src/Application`，不进入 Core）：

- `Service/ParamEngineAdapter/ParamEngineHostMappers.cs`：
  - `ToConditions(ConditionPool)` 复制条件字典；
  - `CreateRequest(CheckListItem, ConditionPool, ParamEngineLayerPlan)` 组装请求并把 `BuyerCode / BuyerIsIndividualTraveler` 映射为审计元数据；
  - `ToParamSet / MergeIntoParamSet` 把核心 `parameters` 转成宿主 `ParamSet` 并合并；
  - `MergeParametersIntoConditions` 把本层结果合并回 `ConditionPool`，供下一层作为条件读取。
- `Service/ParamEngineAdapter/ParamEngineHostOrchestrator.cs`（实现 `IParamEngineHostOrchestrator`）：
  - 按 `ParamEngineLayerPlan` 顺序调用 `IParamEngineRuntime.EvaluateAsync`；
  - 每层结果合并进结果 `ParamSet`，并按 `MergeParametersIntoConditions` 开关回流条件池；
  - 将 `RuleSetNotFoundException / RuleSetValidationException / ArgumentException / 其他异常` 映射为带 `ParamEngineErrorCodes` 的宿主 `Result`。
- `Service/ParamEngineAdapter/HostLoggerParamEngineTelemetry.cs`：把 Core Telemetry Port 事件桥接到宿主 `ILogger`。
- `Service/ParamEngineAdapter/ParamEngineCoreServiceCollectionExtensions.cs`：
  - `AddParamEngineCoreAdapter(IConfiguration)` 注册求值器、校验器、遥测桥、规则集 provider 与 `IParamEngineRuntime`；
  - 默认 provider 读取 `ParamEngine:RuleSetPath`（缺省为输出目录 `param-engine/ruleset.v1.json`），宿主可先注册自己的 `IParamRuleSetProvider`（如数据库快照 provider）覆盖它。
- 宿主 `Program.cs` 已在 `AddAutoRegister` 之后调用 `AddParamEngineCoreAdapter(builder.Configuration)`。

## 8. 确定性与幂等

- 同一 `ruleSetVersion` + 同一 `conditions` + 同一 `traceLevel` 下，结果确定（`reason` 文本可能随版本演进，但 `reasonCode` 与参数稳定）；
- 计算无副作用、无跨调用状态，失败重试安全；
- 发布/激活/回滚的写事务由后续规则管理用例负责，不在本计算协议内。

## 9. HTTP 镜像约定（v1）

- 健康检查：`GET /health` → `{"status":"ok","module":"ParamEngine"}`；
- 计算入口：`POST /api/param-engine/evaluate`，`Content-Type: application/json`，请求/响应/错误体与本文档 §4~§6 完全一致；
- 枚举以字符串传输（`traceLevel`、`conditionResult`、`reasonCode`）；
- 已实现严格反序列化：拒绝未知字段、注释、尾逗号；JSON 解析错误、空请求体、`conditions: null`、非法 `traceLevel` 均返回 HTTP 400 + `REQUEST_INVALID`；
- 已实现统一错误映射：`RULE_SET_NOT_FOUND` → 404，`RULE_SET_VALIDATION_FAILED` → 422（携带 `issues`），`REQUEST_INVALID` → 400，`EVALUATION_FAILED` → 500；`traceId` 取自 `HttpContext.TraceIdentifier`；
- 认证、限流、请求体大小限制由外壳/网关负责，不进入 Core。

## 10. 协议演进

- 新增可选字段/新 `traceLevel` 值/新 `reasonCode` 属于向后兼容扩展；
- 响应新增字段时宿主应忽略未知字段（避免升级顺序耦合）；
- 破坏性变更（字段重命名、语义变化、枚举删除）必须发布 v2 契约与新路由，v1 保留迁移窗口；
- 表达式树节点/函数变更遵循规则集 `schemaVersion` 与 `RuleSetValidator`，与交换协议版本独立；
- 宿主升级模块前先运行 `fixtures/rules-regression` 基线，再切换 active `ruleSetVersion`。
- **边界原则**：`ParamEngine.Core` 的纯净无状态计算逻辑不可变；宿主外壳/外层模型变化较大时，允许小幅调整 `ParamEngine.Application` 层交换字段需求协议，但必须保持版本化并同步契约 Schema 与本文档，不改变 Core 计算语义。

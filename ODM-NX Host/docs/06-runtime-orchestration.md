# 06 运行时编排边界：中性 `EvaluationRequest`，不绑定 `CheckListItem`

对应阶段：**Phase 7 设计约束**（已实现，落地细节见 `docs/07-runtime-orchestration-implementation.md`）。

## 1. 核心决定

`OdmNx.Host.Domain` / `OdmNx.Host.Application` 只承载**与业务单据无关的求值运行时模型与编排逻辑**。
`CheckListItem`、`CheckList`、检测单、订单、测试点、报价单等外部业务上下文不得进入 Host 的领域模型或应用服务签名，只在 `OdmNx.Host.Integration` 中翻译为中性请求。

```text
外部业务上下文（CheckListItem / Order / TestPoint / API 调用方）
        │  只由 Integration 适配器翻译
        ▼
OdmNx.Host.Application：中性 EvaluationRequest / EvaluationRunResult
        │  EvaluationPlanResolver / ApplicabilityResolver / PackageSelection / Orchestrator
        ▼
ODM-NX Core：无状态 AST 求值（RuleSetSnapshot + ParamSet → ParamSet + Trace）
```

这样 ODM-NX Host 可以被检测单、测试点、订单批处理、仿真/回放或其他外部用例复用，不依赖某一种业务单据模型。

## 2. 中性运行期模型（Application 契约 / Domain 值对象）

约定名称可在 Phase 7 实现时微调，但语义边界固定：

### 2.1 `EvaluationRequest`

| 字段 | 类型 | 说明 |
|---|---|---|
| `TestItemId` | `TestItemId` | 本次测试项需求主体 |
| `StandardIds` | `IReadOnlyList<StandardId>` | 本次选择的标准集合（可空集合，表示仅按 TestItem 需求） |
| `BuyerId?` | `BuyerId?` | 可选买家配置作用域 |
| `PackageSelections?` | 中性套餐选择输入 | 外部/人工指定的套餐/套餐行选择；不解析 `MenuName` 字符串 |
| `Inputs` | 参数输入集合/字典 | 操作员、样品、设备、订单提供的运行期输入，不是规则计算生成的参数 |
| `CapabilitySelections` | 能力槽位选择输入集合 | 显式请求/订单指定能力提供者（如 `PreWashProcedure → Standard:ISO-6330`），用于 P8-04；未指定时按套餐/规则/绑定/唯一候选解析 |
| `ApplicabilityOverrides` | 中性指令集合 | 如订单 `ForceTest`；只携带目标与授权结论，不携带 CheckListItem |
| `TraceLevel` | `None / Rules` | 传递给 Core 的追踪级别 |
| `ExternalReference?` | string? | **不透明**外部关联号，仅用于关联/审计，Host 不解析、不作外键 |

### 2.2 `ApplicabilityOverrideDirective`

- `Target`：`TestItem / Standard / RequirementGroup / Parameter` + TargetKey（中性枚举与键值）；
- `RequestedOutcome`：强制适用/保持不适用等；
- `ReasonCode` / `ReasonText`；
- `Authorization`：已由外层或授权端口确认的授权凭证/结论（Host 不依赖旧系统角色模型）。

> 权限判定是否由 Host 端口承担可在实现时确定；无论哪种方式，都使用中性授权契约，不引入 `CheckListItem`。

### 2.3 `EvaluationRunResult`

| 字段 | 说明 |
|---|---|
| `RunId` | Host 生成的求值运行标识（可选） |
| `Outcome` | `Completed / ForcedCompleted / NotApplicable / Invalid / Failed` 等中性结论 |
| `ApplicabilityDecisions` | 每个目标的应用性判定、原因码、被覆盖的原始 N/A 记录与覆盖来源（中性指令引用） |
| `PackageSelectionDecisions` | 选中的套餐行及冲突裁决结果 |
| `EvaluationPlanSnapshot` | 有序 LayerPlan（作用域、规则集引用/版本、生产者选择）与 `CapabilityProviderDecisions`（能力槽位提供者选择，P8-04），供 Core 逐层执行与重放 |
| `ParameterResolutions` / `ParamSet` | 参数来源、生成/输入值、规则 Trace 摘要 |
| `Diagnostics` | 校验、缺失、冲突等非异常诊断信息 |

### 2.4 运行记录（可选持久化）

若 Phase 7 需要重放，Host 可拥有中性 `evaluation_runs` 记录：

- 主键 `EvaluationRunId`；
- 保存 `EvaluationRequest` 摘要、`EvaluationPlanSnapshot`、`EvaluationRunResult`/快照版本与 Trace；
- 可保存不透明 `ExternalReference`，但**不建到 CheckListItem 的外键，不出现 CheckListItem 字段**；
- 外部业务单据（如 CheckListItem）只保存 `EvaluationRunId`，如何展示与流程流转由外部宿主负责。

## 3. 各层职责边界

| 层 | 负责 | 不负责 |
|---|---|---|
| 外部业务上下文（现有 Web 宿主 / 未来其它调用方） | 检测单/订单/测试点流程、人工输入采集、权限 UI、业务单据持久化、展示报告 | 规则集组合、需求展开、N/A 判定、套餐冲突裁决 |
| `OdmNx.Host.Integration` | 旧 `CheckListItem/ConditionPool/...` ↔ `EvaluationRequest/EvaluationRunResult` 翻译；旧类型只在此层出现 | 领域规则、求值算法 |
| `OdmNx.Host.Application` | 中性运行时编排：套餐选择、`ApplicabilityResolver`、需求展开、生产者选择、DAG/拓扑排序、逐层调用 Core、运行结果汇总 | 感知 CheckList/Order/TestPoint 类型、直接操作宿主业务表 |
| `OdmNx.Host.Domain` | 配置聚合与不变式；中性运行期值对象/枚举（如需要持久化运行记录） | 业务单据生命周期、UI/流程状态 |
| `ODM-NX Core` | 纯 AST 求值、三值逻辑、Trace | 任何宿主概念 |

## 4. Phase 7 调整后的编排流程

1. 外部调用方在 `OdmNx.Host.Integration` 中把 `CheckListItem` / 订单 / 测试点翻译为 `EvaluationRequest`；
2. `PackageSelectionResolver` 解析套餐选择并处理冲突（默认 `ConflictError`，不静默取首个）；
3. `ApplicabilityResolver` 结合 `ApplicabilityPolicy` 与中性 `ApplicabilityOverrideDirective` 产出 `ApplicabilityDecision`（保留被覆盖的原始 N/A 决策）；
4. `EvaluationPlanResolver` 展开需求、选择生产者作用域、按依赖 DAG 拓扑排序，产出 `EvaluationPlanSnapshot`；
5. `EvaluationOrchestrator` 按计划逐层通过 `ScopedRuleSetProvider` 获取快照、调用 Core，回流生成参数并汇总 `EvaluationRunResult`；
6. Integration 层把 `EvaluationRunResult` 映射回外部调用方；需要重放时由外部单据保存 `EvaluationRunId`（或由 Host 中性运行记录保存完整快照）。

## 5. 对 Phase 7 命名与测试的影响

- 不再使用“CheckListItem 运行期快照”表述，改为“中性运行期快照 / `EvaluationRunResult` / 可选 `evaluation_runs`”；
- 运行时测试使用中性 `EvaluationRequest` 夹具，不以 `CheckListItem` 为输入；
- `CheckListItem` 相关测试与转换后续放在 `OdmNx.Host.Integration` 或旧宿主组合根层；
- Phase 6 的 `ScopedRuleSetProvider`、发布/绑定/策略模型无需改动。

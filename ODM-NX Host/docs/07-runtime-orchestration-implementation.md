# 07 中性运行时编排实现（Phase 7）

对应阶段：**Phase 7**。
对应代码：

- Contracts：`src/OdmNx.Host.Application/Contracts/RuntimeContracts.cs`
- Ports：`src/OdmNx.Host.Application/Interfaces/IRuntimeOrchestrationServices.cs`
- Orchestration：
  - `Orchestration/RuntimeConditionContextBuilder.cs`
  - `Orchestration/PackageSelectionResolver.cs`
  - `Orchestration/ApplicabilityResolver.cs`
  - `Orchestration/EvaluationPlanResolver.cs`
  - `Orchestration/EvaluationOrchestrator.cs`
- 仓储扩展：`IPublicationAndPolicyRepositories.cs` / `PublicationAndPolicyRepositories.cs`
- DI：`Extensions/HostApplicationServiceCollectionExtensions.cs`
- 测试：`tests/OdmNx.Host.Infrastructure.Tests/RuntimeOrchestrationTests.cs`

本阶段不新增数据库表/迁移；可选的中性运行记录持久化暂缓，结果中的 `RunId` / `ExternalReference` 已为后续存储预留。

## 1. 中性运行时契约

`EvaluationRequest` 不包含任何 CheckListItem / Order / TestPoint 类型：

| 字段 | 说明 |
|---|---|
| `TestItemId` | 测试项标识 |
| `StandardIds` | 本次选择的标准集合（去重、忽略大小写） |
| `BuyerId?` | 可选买家标识 |
| `PackageSelections` | 中性套餐/套餐行选择输入（`PackageId` + 可选 `LineId`） |
| `Inputs` | 运行期输入参数；每层执行时覆盖前序层生成值 |
| `ApplicabilityOverrides` | 中性强制适用指令（含 `IsAuthorized` / 授权引用 / 原因） |
| `TraceLevel` | 透传 Core `EvaluationTraceLevel` |
| `ExternalReference?` | 不透明外部关联号，Host 不解析 |

输出 `EvaluationRunResult`：

- `Outcome`：`Completed / ForcedCompleted / PartiallyNotApplicable / NotApplicable`
- `PackageSelections`：套餐选择决策与策略来源（Explicit / BuyerPackageDefault / Priority / EquivalentDedupe）
- `ApplicabilityDecisions`：全部适用性决策（含被覆盖前原始 N/A 决策链）
- `Plan`：`EvaluationPlanSnapshot`（拓扑序层、有效需求、诊断）；整体 N/A 时为 `null`
- `Parameters` / `ParameterResolutions`：最终参数与每个参数的来源层/作用域/规则集引用
- `LayerExecutions`：各层 Core 规则执行摘要与 `RuleMatchTrace`
- `Diagnostics`：稳定码诊断（需求组 Unknown、未授权覆盖、未知适用性条件等）
- `RunId` / `EvaluatedAtUtc` / `ExternalReference`

## 2. 编排流水线

```text
EvaluationOrchestrator.EvaluateAsync
  1. 请求归一化与校验（ID/枚举/空集合 → HOST_INVALID_REQUEST）
  2. PackageSelectionResolver
  3. ApplicabilityResolver
     └─ 整体 NotApplicable → 直接返回（不展开需求、不执行规则）
  4. EvaluationPlanResolver.ResolveControlLayersAsync（Active RequirementPolicy + BuyerManual RequirementPolicy）
  5. 逐层执行控制层 → 控制输出字典
  6. EvaluationPlanResolver.ResolveAsync（控制输出 + 输入 → 激活需求组 + 绑定需求 + 层 DAG 拓扑）
  7. 逐层执行非控制层（Core IParamEngineRuntime.EvaluateAsync）
  8. 参数级 N/A 写 "N/A"；汇总 Outcome / Resolutions / Traces / Diagnostics
```

条件上下文构造（`RuntimeConditionContextBuilder`）：

- 基础值：前序层生成参数；
- 覆盖：`request.Inputs` 覆盖生成值（保证订单/人工输入优先）；
- 结构化套餐上下文附加到 `Manual`：
  - `Manual.SelectedPackage`（`PackageId / PackageLineId / MenuName / TestItemId`）
  - `Manual.Selections`（本次全部套餐选择）
  - 兼容字段 `MenuName`（输入中未显式提供时取当前评估项对应套餐名）

## 3. `PackageSelectionResolver`

- 无 `BuyerId` 时返回空决策；带 `PackageSelections` 但无 `BuyerId` 返回 `HOST_INVALID_REQUEST`；
- 买家不存在返回 `HOST_NOT_FOUND`；
- 仅 `Active` 套餐参与选择；显式选择非 Active 套餐/行、目标不匹配返回 `HOST_DOMAIN_RULE_VIOLATION`；
- 显式选择：按 `PackageId` + 可选 `LineId` 精确选择；未给 `LineId` 时选择该套餐内匹配当前 TestItem / Standard / StandardFamily 的行；
- 自动选择：按 `Buyer.DefaultPackageSelectionPolicy`：
  - `ConflictError`（默认）：多个套餐都匹配 → `HOST_CONFIGURATION_CONFLICT`；
  - `ExplicitPick`：多个匹配但无显式选择 → `HOST_CONFIGURATION_CONFLICT`；
  - `Priority`：取套餐行最小优先级（null 视为最大）；并列仍冲突；
  - `EquivalentDedupe`：比较匹配行签名（目标、RuleSetRef、Priority、IsDefault），全部等价时按 PackageId 字典序取首个，否则冲突。

套餐行匹配规则：`TestItemId` 等于请求 TestItem，或 `StandardId` 属于请求标准，或 `StandardFamilyId` 属于请求标准的所属标准族。

## 4. `ApplicabilityResolver`

- 收集作用域：`Global`、`TestItem`、`Buyer`、所选 `Standard`、`StandardFamily`；
- 仅 `Status == Active` 的适用性策略参与评估；
- 使用 Core `IConditionEvaluator` 对策略 `ConditionJson` 在当前条件上下文（含 `Manual` 套餐上下文）求值；
- 目标映射：
  - `TestItem`：TargetKey 为空或等于请求 TestItem；
  - `Standard`：TargetKey 匹配所选标准；为空时按策略作用域（Standard 或 StandardFamily 所属标准）应用；
  - `RequirementGroup` / `Parameter`：按 TargetKey 应用（要求非空）；
- 默认补齐 TestItem 与每个所选 Standard 的 `DEFAULT_APPLICABLE` 决策；
- 裁决：同一目标任意 `NotApplicable` 优先于普通 `Applicable`；普通 Applicable 不覆盖 N/A；
- 强制适用指令：
  - `ForceApplicable=false`、目标键缺失/不匹配 → 诊断忽略；
  - `IsAuthorized=false` → 忽略并记录 `APPLICABILITY_OVERRIDE_UNAUTHORIZED`；
  - 已授权且命中 N/A → 生成 `ForcedApplicable` 决策，原 N/A 保存在 `OverriddenDecision`，并保留覆盖原因/授权引用；
  - 已授权但无匹配 N/A → 记录 `APPLICABILITY_OVERRIDE_NO_EFFECT`；
- 总体结论：
  - TestItem 最终 N/A，或所有所选 Standard 均 N/A → `NotApplicable`；
  - 部分 Standard N/A → `PartiallyNotApplicable`；
  - 存在强制适用且无剩余 N/A → `ForcedCompleted`；
  - 否则 `Completed`。

## 5. `EvaluationPlanResolver`

### 5.1 控制层

- 读取 `Global / TestItem / Buyer` 作用域下 Active `RequirementPolicy`，校验关联 `RuleSetPublication` 存在且状态为 `Published/Active`，层引用取其 `Reference`；
- 读取买家启用中的 `BuyerManualPolicy`（`RequirementPolicy` 与 `OverrideRuleSet`）：
  - `RequirementPolicy` 进入控制层（Stage 0）；
  - `OverrideRuleSet` 进入计划层（Stage 30），`TargetParameters` 作为提供参数声明；
- 控制层按 `(ScopeType, ScopeKey, LayerKey)` 稳定排序。

### 5.2 需求展开

- 需求组：
  - 存在最终 `RequirementGroup:NotApplicable` 决策 → 跳过；
  - `ActivationConditionJson` 为空 → 激活；
  - 否则用控制输出 + 请求输入构造的上下文求值：`True` 激活，`False` 跳过，`Unknown` 跳过并记录 `REQUIREMENT_GROUP_ACTIVATION_UNKNOWN`；JSON 非法记录 `REQUIREMENT_GROUP_CONDITION_INVALID`；
- 匹配当前 TestItem 与所选（且非 N/A）标准/标准族、状态为 Active 的 `TestItemStandardBinding`：
  - 额外参数需求展开为 `EffectiveRequirement`（GroupKey 形如 `Binding:{StandardId|StandardFamilyId}`）；
  - `SupplementRuleSetRef` 生成 `TestItemStandardBinding` 层（Stage 25）；
- 参数级最终 N/A 的需求从有效需求中排除，由编排器写入 `"N/A"`。

### 5.3 规则层与 DAG

| Stage | 层来源 | ScopeType |
|---|---|---|
| 0 | RequirementPolicy / BuyerManual RequirementPolicy | 对应作用域 |
| 10 | 套餐选择行 `RuleSetRef` | `BuyerPackageItem` |
| 20 | Preparation/EquipmentProfile 能力提供者或标准/标准族 | `Standard` / `StandardFamily` / `ProcedureProfile` |
| 25 | 绑定 `SupplementRuleSetRef` | `TestItemStandardBinding` |
| 30 | BuyerManual `OverrideRuleSet` | `Buyer` |
| 35 | 其他角色能力提供者 | 对应作用域 |
| 40 | 其他角色标准/标准族 | `Standard` / `StandardFamily` |

- 激活需求组声明 `RequiredCapabilities` 时，按显式请求 > 套餐行绑定 > 买家 manual 控制输出（`CapabilityProvider.{Capability}`）> Binding 默认 > 唯一 Active 候选解析提供者；
- 选中提供者加入计划层，层键 `"{ScopeType}:{ScopeKey}"` 与已选标准/标准族层去重；决策记录在 `EvaluationPlanSnapshot.CapabilityProviderDecisions`；详见 `docs/14-capability-provider-selection.md`；
- 只纳入当前适用（非 N/A）的标准/标准族；
- 每个标准/标准族层的 `ProvidedParameters` / `RequiredInputs` 来自 `StandardParameterContribution` 声明；
- 构建参数依赖：
  - 若 `RequiredInput` 已在请求 `Inputs` 或控制输出中 → 无需层依赖；
  - 否则在提供该参数的其他层中按 `IsDefaultProducer` 优先、`Priority` 最小裁决；唯一胜者形成依赖边；
  - 无提供者 → `HOST_MISSING_PRODUCER`；多个并列提供者 → `HOST_CONFIGURATION_CONFLICT`；
- Kahn 拓扑排序，就绪集合按 `(Stage, ScopeType, ScopeKey, LayerKey)` 稳定排序；存在环 → `HOST_CONFIGURATION_CONFLICT`；
- `EvaluationPlanSnapshot` 包含控制层（`IsControlLayer=true`）与所有普通层，便于回放与审计；控制层由编排器先执行，普通层按 `Order` 执行。

## 6. 执行与错误映射

- 每层调用 Core `IParamEngineRuntime.EvaluateAsync`，请求 `RuleSetVersion = layer.RuleSetReference`；
- Core `RuleSetNotFoundException` → `HOST_CONFIGURATION_CONFLICT`；
- Core `RuleSetValidationException` → `HOST_DOMAIN_RULE_VIOLATION`（带校验问题明细）；
- 其他执行异常 → `HOST_INTERNAL_ERROR`；
- 请求/用例校验失败 → `HOST_INVALID_REQUEST` / `HOST_NOT_FOUND` / `HOST_DOMAIN_RULE_VIOLATION` / `HOST_CONFIGURATION_CONFLICT` / `HOST_MISSING_PRODUCER`；
- 可取消时透传 `OperationCanceledException`。

## 7. DI 注册

`AddHostApplicationServices()` 新增注册：

- `IConditionEvaluator → ConditionEvaluator`（Singleton）
- `IParamEngineRuntime → ParamEngineRuntime`（Scoped）
- 4 个解析器/编排器接口（Scoped）

组合根仍需调用 `AddHostInfrastructure(connectionString)` 提供 `IParamRuleSetProvider`（`ScopedRuleSetProvider`）、`ICapabilityProviderCatalog`（`CapabilityProviderCatalog`）及仓储。

## 8. 测试覆盖

`RuntimeOrchestrationTests` 使用 EF InMemory + 真实仓储 + `ScopedRuleSetProvider` + `ParamEngineRuntime` 做端到端验证：

1. 控制策略输出 → 需求组激活 → 套餐/绑定/买家手动/标准层 → 参数依赖拓扑 → Core 执行 → 来源/Trace（含 `Manual.SelectedPackage` 嵌套条件）；
2. 标准 N/A、授权强制覆盖（保留原 N/A 链）与未授权指令忽略；
3. 套餐选择策略（ConflictError / Explicit / Priority / EquivalentDedupe / 非 Active 拒绝）；
4. 需求组级 N/A 跳过、参数级 N/A 写 `"N/A"`；
5. 缺失输入提供者 → `HOST_MISSING_PRODUCER`；
6. 中性请求校验与缺失 TestItem/Buyer/Standard 错误码；
7. 能力槽位提供者选择（`CapabilityProviderResolutionTests`）：Binding 默认 / 套餐行 / 显式请求 / BuyerManual 控制输出 / `ProcedureProfile` / 冲突与未激活跳过。

当前四个测试工程共 **109** 个测试通过（Domain 24 / Authoring 6 / Application 12 / Infrastructure 67）。

## 9. 暂缓/后续

- P8-01 ~ P8-08、P8-12 已实现；P8-10 旧主数据导入基础版已实现（旧 Web `OdmNxShell/Migration` + Host `IConfigurationImportService`，见 `docs/23`）；P8-09 旧规则转换不实施；旧 Web 宿主最小接入与计算输入契约已实现，见 `docs/09` ~ `docs/10`、`docs/14` ~ `docs/23`；
- 新规则编写/注入器 A1 ~ A7 已实现（`OdmNx.Host.Authoring`，见 `docs/11-rule-authoring-injection.md`）；
- 剩余 Phase 8 候选：P8-11 中性影子对比框架，逐项确认后再实施。

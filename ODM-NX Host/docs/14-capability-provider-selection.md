# 14 能力槽位与提供者选择（P8-04）

> 对应问题：Pilling Resistance 算出 `Mode = Washed-Sample Mode` 后，需要一组洗涤参数；
> ISO 6330 / AATCC 135/150 / Miele `ProcedureProfile` 都可能提供，如何决定调用哪个规则集？
>
> 结论：Core 不参与选择；Host 在需求组激活后按“能力槽位 → 提供者作用域”解析，并把选中的规则层加入求值计划。

## 1. 两个正交问题

1. **是否需要某项能力**：由需求组激活条件控制。需求组声明 `RequiredCapabilities`（如 `PreWashProcedure`），只有组激活时才产生能力槽位。
2. **由哪个作用域提供**：`Standard` / `StandardFamily` / `ProcedureProfile` 通过 `ProvidedCapabilities` 声明能力，通过 `RuleSetRef` 指向规则集发布快照；Host 按优先级链选择一个提供者。

`Mode` 只负责触发需求组，不直接指定 ISO 6330 或 AATCC 135。

## 2. 领域模型补充

| 聚合/实体 | 新增字段 | 说明 |
|---|---|---|
| `RequirementGroup` | `RequiredCapabilities` | 本组激活时所需能力槽位（忽略大小写去重） |
| `PackageItemLine` | `CapabilityBindings` | 套餐行显式声明的 `能力 → 提供者引用` |
| `TestItemStandardBinding` | `CapabilityBindings` | Item × Standard/Family 默认 `能力 → 提供者引用` |
| `RuleSetScopeType` | `ProcedureProfile` | 支持 `ProcedureProfile:<id>@<version>` 规则集发布 |

提供者引用格式（忽略大小写）：

```text
Standard:<StandardId>
StandardFamily:<StandardFamilyId>
ProcedureProfile:<ProcedureProfileId>
```

持久化新增 JSON 列：

- `test_item_requirement_groups.required_capabilities`
- `buyer_package_lines.capability_bindings`
- `test_item_standard_bindings.capability_bindings`

迁移：`AddCapabilityProviderSelection`，同时同步 `database/schema-v1.sql`。

## 3. 提供者选择优先级

`EvaluationPlanResolver` 对每个激活的必需能力按以下顺序查找首选引用：

1. `EvaluationRequest.CapabilitySelections`（显式请求/订单指定）
2. 当前选中套餐行的 `CapabilityBindings`
3. 控制层输出保留键 `CapabilityProvider.{Capability}`（买家 manual `RequirementPolicy` 规则可产出，例如 `CapabilityProvider.PreWashProcedure = "Standard:ISO-6330"`；该保留键仅作内部选择信号，Authoring 目标参数校验与 P8-02 参数定义校验均跳过该前缀）
4. 匹配的 Active `TestItemStandardBinding.CapabilityBindings`（多条时取 `Priority` 最小；并列不同引用报冲突）
5. 若未配置选择且只有唯一 Active 提供者（且具备 `RuleSetRef`）→ 自动选中

同一来源出现多个不同引用 → `HOST_CONFIGURATION_CONFLICT` + `CAPABILITY_PROVIDER_CONFLICT`，不静默取第一个。

选中后校验：

- 提供者必须存在、`Status = Active`、声明该能力且配置 `RuleSetRef`，否则失败并返回稳定诊断码（`CAPABILITY_PROVIDER_NOT_FOUND / INACTIVE / CAPABILITY_MISSING / RULESET_MISSING / REFERENCE_INVALID`）；
- 无任何可用提供者 → `HOST_MISSING_PRODUCER` + `CAPABILITY_PROVIDER_MISSING`。

## 4. 计划与执行

- 选中提供者投影为 `EvaluationPlanLayer`：
  - `ScopeType` 对应 `Standard / StandardFamily / ProcedureProfile`；
  - `ScopeKey` 为提供者标识；
  - `ProvidedParameters / RequiredInputs` 来自其 `StandardParameterContribution`；
  - 层键 `"{ScopeType}:{ScopeKey}"` 与已选标准/标准族层去重；
  - Preparation / EquipmentProfile 阶段 20，其余 35，实际顺序由参数依赖 DAG 决定（通常先于主测试标准 Stage 40）。
- `EvaluationPlanSnapshot.CapabilityProviderDecisions` 记录每个能力槽位的候选、资格、选中提供者、规则集引用与选择来源（`ExplicitRequest / BuyerPackageLine / BuyerManualControlOutput / BindingDefault / UniqueCandidate`）。
- 执行仍由现有 `EvaluationOrchestrator` 完成，Core 只拿到层规则集与当次条件上下文，不感知能力槽位。

Pilling 示例计划：

```text
RequirementPolicy (Mode = Washed-Sample Mode)
  → Standard:ISO-6330 (PreWashProcedure, WashCycles=...)
  → Standard:ISO-12945-2 (PillingGrade, requires WashCycles)
```

## 5. 明确边界

- “套餐未声明提供者”表示回退到后续优先级，不等同于“不预洗”；明确不预洗应通过控制输出 `Mode = Original-Sample Mode` 使需求组不激活。
- 能力槽位一次只选择一个提供者作用域；同一能力需要局部覆盖时走已有 BuyerManual 覆盖层或请求输入，不拼散多个提供者规则集。
- 当前未实现：多提供者并列时的 `SourcePrecedence`/`Sealed` 裁决（P8-03 暂缓）；跨参数多层依赖高级策略仍按 DAG/贡献声明处理。

## 6. 测试覆盖

- `CapabilityProviderResolutionTests`：
  - Binding 默认选择 ISO 6330，并先于主测试标准执行；
  - 需求组未激活时不解析/不加入提供者层；
  - 套餐行绑定优先于 Binding 默认，显式请求优先于套餐行；
  - 买家 manual 控制输出选择提供者；多候选无选择时返回冲突；
  - 无 Active 提供者（含仅存在 Draft 提供者）返回 `HOST_MISSING_PRODUCER` 并保留 inactive 原因；
  - 显式选择 `ProcedureProfile` 并可执行。
- `CapabilityProviderDomainTests`：能力集合/绑定归一化、去重与聚合存储。
- `TestItemService` / `BuyerService` / `TestItemStandardBindingService` DTO 与命令已透传新字段。

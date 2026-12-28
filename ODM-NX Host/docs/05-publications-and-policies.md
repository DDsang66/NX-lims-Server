# 05 规则集发布、绑定与策略：`RuleSetPublication` / `TestItemStandardBinding` / `RequirementPolicy` / `ApplicabilityPolicy`

对应阶段：**Phase 6**。
对应代码：

- Domain：
  - `src/OdmNx.Host.Domain/Aggregates/Publications/RuleSetPublication.cs`
  - `src/OdmNx.Host.Domain/Aggregates/Bindings/TestItemStandardBinding.cs`
  - `src/OdmNx.Host.Domain/Aggregates/Policies/RequirementPolicy.cs`、`ApplicabilityPolicy.cs`、`PolicyValidation.cs`
  - Enums：`PublicationEnums.cs`（`RuleSetScopeType`、`RuleSetPublicationStatus`、`ApplicabilityTargetType`、`ApplicabilityOutcome`）
- Application：
  - `Services/CoreRuleSetJson.cs`、`RuleSetPublicationService.cs`、`TestItemStandardBindingService.cs`、`PolicyServices.cs`
  - `Contracts/PublicationAndPolicyContracts.cs`
  - `Interfaces/IPublicationAndPolicyRepositories.cs`、`IPublicationAndPolicyServices.cs`
- Infrastructure：
  - `Persistence/Configurations/RuleSetPublicationConfiguration.cs`、`TestItemStandardBindingConfiguration.cs`、`PolicyConfigurations.cs`
  - `Repositories/PublicationAndPolicyRepositories.cs`
  - `Providers/ScopedRuleSetProvider.cs`
- SQL：`database/schema-v1.sql`（Phase 6 追加 5 张表）
- EF Migration：`Persistence/Migrations/*_AddPublicationsAndPolicies.cs`

## 1. 聚合定位

Phase 6 打通“配置 → 已发布快照 → Core 计算”的最后一段配置链路：

- **`RuleSetPublication`**：作用域化规则集发布快照，承载 Core `RuleSetSnapshot` JSON，负责版本、唯一 Reference、内容哈希与 `Draft → Published → Active → Archived` 生命周期；
- **`TestItemStandardBinding`**：`TestItem × (Standard | StandardFamily)` 绑定，声明补充规则集引用、生产者偏好/优先级、生效状态与额外参数需求；
- **`RequirementPolicy`**：把某个作用域（TestItem / Buyer 等）关联到已发布规则集快照，用于产出控制输出（如 `RequiresPreWash`）；
- **`ApplicabilityPolicy`**：以 Core 条件表达式描述某目标是否适用（N/A），保存条件 JSON、Outcome、原因码/文本与版本；
- **`ScopedRuleSetProvider`**：实现 Core `IParamRuleSetProvider`，按 Reference 或 Global 当前 Active 快照读取并反序列化为 `RuleSetSnapshot`。

本阶段只提供配置管理、静态校验与快照读取；EvaluationPlan 组合、多个生产者冲突解析、N/A 实际判定与套餐运行期选择在 Phase 7。

## 2. 领域模型

### 2.1 `RuleSetScopeType` / `RuleSetPublicationStatus`

- `RuleSetScopeType`：`Global / StandardFamily / Standard / TestItem / Buyer / BuyerPackageItem / TestItemStandardBinding / ProcedureProfile`
- `RuleSetPublicationStatus`：`Draft / Published / Active / Archived`

### 2.2 `RuleSetPublication`

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | 聚合根标识 |
| `ScopeType` | `RuleSetScopeType` | 作用域类型，创建后不可变 |
| `ScopeKey` | string | Global 时为空字符串；非 Global 必填，最大 128 |
| `Version` | string | 快照版本，最大 64，创建后不可变 |
| `SchemaVersion` | string | Core AST schema 版本，默认 `"1.0"`，最大 32 |
| `Reference` | string | 唯一引用：`Global@{version}` 或 `{ScopeType}:{ScopeKey}@{version}` |
| `RuleSetJson` | string | Core `RuleSetSnapshot` JSON，最大 4MB |
| `ContentHash` | string | JSON 去首尾空白后的 SHA-256 十六进制小写 |
| `Status` | `RuleSetPublicationStatus` | 默认 Draft |
| `PublishedAtUtc / PublishedBy` | DateTime? / string? | 发布审计 |
| `ActivatedAtUtc / ActivatedBy` | DateTime? / string? | 启用审计（UTC） |
| 审计字段 | — | `CreatedAtUtc/UpdatedAtUtc/...` + RowVersion |

行为与不变式：

- `Create`：校验枚举、作用域 Key、版本、schema 版本与 JSON 非空/长度；初始为 Draft；
- `UpdateDraftContent`：仅 Draft 允许，重新计算 ContentHash；发布后内容不可变；
- `Publish(utcNow, actor)`：仅 Draft → Published，记录 UTC 发布时间与操作人；
- `Activate(utcNow, actor)`：仅 Published → Active；已 Active 幂等；
- `Archive()`：置为 Archived，幂等；
- 应用服务 `ActivateAsync` 在启用目标快照时，会把同 `(ScopeType, ScopeKey)` 的旧 Active 快照自动归档，保证单作用域唯一 Active。

### 2.3 `TestItemStandardBinding`

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | 聚合根标识 |
| `TestItemId` | `TestItemId` | 目标测试项（必填） |
| `StandardId?` | `StandardId?` | 目标标准（与 StandardFamilyId 二选一） |
| `StandardFamilyId?` | `StandardFamilyId?` | 目标标准族（与 StandardId 二选一） |
| `SupplementRuleSetRef?` | string? | 补充规则集引用占位（最大 128） |
| `ProducerPreference?` | string? | 多生产者冲突首选作用域标识（最大 128） |
| `Priority?` | int? | 优先级，非负 |
| `Status` | `ScopeStatus` | 绑定状态 |
| `EffectiveDateUtc?` | DateTime? | 生效时间（UTC） |
| `ExtraParameterRequirements` | owned 集合 | 该绑定新增的额外参数需求，语义复用 `TestItemParameterRequirement` |
| `CapabilityBindings` | `IReadOnlyList<CapabilityProviderBinding>` | Item × Standard/Family 的能力槽位默认提供者绑定（P8-04） |
| 审计字段 | — | UTC 审计 + RowVersion |

行为：`Create`、`Update`、`ChangeStatus`、`SetRequirement`（按 ParamName 忽略大小写 upsert）、`RemoveRequirement`、`FindRequirement`。额外需求沿用参数定义引用规则（ParamName 去空白、`UseDefault` 必须提供 DefaultValue 等），应用层负责校验引用参数存在且 Active。

### 2.4 `RequirementPolicy`

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | 聚合根标识 |
| `PolicyKey` | string | 作用域内唯一（忽略大小写），最大 64 |
| `ScopeType / ScopeKey` | `RuleSetScopeType` / string | 策略作用域；Global 时 ScopeKey 为空 |
| `RuleSetPublicationId` | Guid | 关联规则集发布入口 Id（非空 Guid） |
| `IsEnabled` | bool | 是否启用 |
| `Status` | `ScopeStatus` | 默认 Draft |
| 审计字段 | — | UTC 审计 + RowVersion |

应用层创建/更新时校验关联发布快照存在且状态为 `Published` 或 `Active`。

### 2.5 `ApplicabilityPolicy`

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | 聚合根标识 |
| `PolicyKey` | string | 同作用域/版本唯一（忽略大小写），最大 64 |
| `ScopeType / ScopeKey` | `RuleSetScopeType` / string | 策略作用域 |
| `TargetType` | `ApplicabilityTargetType` | `TestItem / Standard / RequirementGroup / Parameter` |
| `TargetKey?` | string? | 目标 Key，最大 128 |
| `ConditionJson` | string | Core `ConditionNode` JSON，最大 8000 |
| `Outcome` | `ApplicabilityOutcome` | `Applicable / NotApplicable` |
| `ReasonCode` | string | 稳定原因码，最大 64 |
| `ReasonText?` | string? | 可读说明，最大 1000 |
| `Version` | string | 策略版本，默认 `"1.0"`，最大 64 |
| `Status` | `ScopeStatus` | 默认 Draft |
| 审计字段 | — | UTC 审计 + RowVersion |

应用层创建/更新时通过 `CoreRuleSetJson.ValidateCondition` 将条件反序列化为 Core `ConditionNode` 并用 `RuleSetValidator` 做结构校验。

## 3. 应用层用例

### 3.1 `CoreRuleSetJson`

- `Options`：与 Core 交换协议一致的 Web camelCase、大小写不敏感；
- `TryDeserializeRuleSet / DeserializeRuleSet`：Core `RuleSetSnapshot` 反序列化；
- `ValidateRuleSet(expectedVersion, expectedSchemaVersion, json)`：校验 JSON 可解析、snapshot 的 `version/schemaVersion` 与发布记录一致，并执行 `RuleSetValidator.Default.Validate`；
- `ValidateCondition(json)`：解析 `ConditionNode`，包装为临时规则后执行 `RuleSetValidator` 结构校验。

### 3.2 `RuleSetPublicationService`

| 方法 | 行为 |
|---|---|
| `CreateAsync` | 创建草稿（先经领域校验），再由 `CoreRuleSetJson.ValidateRuleSet` 校验；重复 Reference 返回 `HOST_ALREADY_EXISTS`；校验失败返回 `HOST_DOMAIN_RULE_VIOLATION` 并带校验错误明细 |
| `UpdateContentAsync` | 仅 Draft 可更新；重新执行 Core 校验 |
| `PublishAsync` | Draft → Published，记录 UTC 时间与操作人 |
| `ActivateAsync` | Published → Active，同时归档同作用域旧 Active（幂等） |
| `ArchiveAsync` | 置为 Archived |
| `GetAsync` | 查询发布元数据 |

### 3.3 `TestItemStandardBindingService`

- 创建/更新：校验 TestItem、Standard、StandardFamily 存在；同一 TestItem + 目标 Standard/StandardFamily 不允许重复创建；
- 额外需求：`SetRequirementAsync` 校验参数定义存在且 Active；`RemoveRequirementAsync` 不存在返回 `HOST_NOT_FOUND`；
- 状态变更与查询：`ChangeStatusAsync`、`GetAsync`。

### 3.4 `RequirementPolicyService` / `ApplicabilityPolicyService`

- `RequirementPolicyService`：创建/更新校验关联发布存在且状态为 Published/Active；同作用域 PolicyKey 唯一；支持状态变更与查询；
- `ApplicabilityPolicyService`：创建/更新校验 Core 条件 JSON；同作用域 PolicyKey + Version 唯一；支持状态变更与查询。

## 4. 作用域规则集 provider

`OdmNx.Host.Infrastructure.Providers.ScopedRuleSetProvider` 实现 Core `IParamRuleSetProvider`：

- 构造注入 `IRuleSetPublicationRepository`；
- `GetAsync(version, ct)`：
  - `version` 为空/空白：读取 Global 作用域当前 `Active` 快照；
  - `version` 非空：按 `Reference` 精确查找（忽略大小写）；
- 仅 `Published` 或 `Active` 状态返回 `RuleSetSnapshot`；`Draft` / `Archived` / 不存在返回 `null`；
- 使用 `CoreRuleSetJson.DeserializeRuleSet` 反序列化已存储 JSON。

> 说明：`ScopedRuleSetProvider` 当前注册为 Scoped（依赖 Scoped 仓储）。后续组合根按求值生命周期选择作用域；如需要跨请求复用，可在 Phase 7 引入缓存或独立作用域读取端口。

## 5. 持久化映射

| 表 | 关键列/索引 |
|---|---|
| `rule_set_publications` | `reference` 唯一索引 `UX_rule_set_publications_reference`；`(scope_type, scope_key, status)` 查询索引；JSON 存 `nvarchar(max)` |
| `test_item_standard_bindings` | `test_item_id` 索引；`standard_id` / `standard_family_id` 可空；`capability_bindings nvarchar(max)` JSON 数组（迁移 `AddCapabilityProviderSelection`） |
| `test_item_standard_binding_requirements` | owned 表 FK `binding_id` 级联删除；`(binding_id, param_name)` 唯一；`param_name` 索引 |
| `requirement_policies` | `(scope_type, scope_key, policy_key)` 唯一；`rule_set_publication_id` 索引（逻辑引用，不建跨表外键） |
| `applicability_policies` | `(scope_type, scope_key, policy_key, version)` 唯一 |

仓库查询对 Reference、ScopeKey、PolicyKey 使用大小写不敏感比较（SQL Server 默认 CI collation；同时兼容 InMemory 测试）。`RuleSetPublicationId` 与 `SupplementRuleSetRef` 当前为逻辑引用/字符串引用，避免跨聚合强外键；引用完整性由应用服务校验。

## 6. 测试覆盖

- Domain（`PublicationAndPolicyTests`）：发布引用/哈希/草稿不可变/生命周期；绑定目标二选一/优先级/需求默认值一致性；两种策略校验与状态流转。
- Application（`PublicationAndPolicyServiceTests`）：Core 规则集 JSON 版本/schema 校验、重复引用、发布/启用归档旧 Active；绑定目标存在性/重复/参数 Active 校验；策略对发布状态、条件 JSON 校验与唯一性。
- Infrastructure（`PublicationAndPolicyPersistenceTests`）：5 张表 EF 往返与更新审计；`ScopedRuleSetProvider` 对 Draft/Published/Active/Archived、Global Active、作用域 Reference 的解析行为。

当前三个测试工程共 **44** 个测试通过（Domain 21 / Application 12 / Infrastructure 11）。

## 7. 下一步

**Phase 7 已完成**：中性运行时编排 `EvaluationRequest` / `EvaluationRunResult`、`EvaluationPlanResolver`、`ApplicabilityResolver`、`PackageSelectionResolver`、N/A 决策与中性 `ApplicabilityOverrideDirective`；`CheckListItem` 等外部业务上下文只在 `OdmNx.Host.Integration` 翻译，不进入 Host Domain/Application（见 `docs/06-runtime-orchestration.md`、`docs/07-runtime-orchestration-implementation.md`）。

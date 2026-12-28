# 02 测试项需求契约聚合：`TestItem`

对应阶段：**Phase 3**。
对应代码：

- Domain：`src/OdmNx.Host.Domain/Aggregates/TestItems/TestItem.cs`、`RequirementGroup.cs`、`TestItemParameterRequirement.cs`
- ValueObject：`src/OdmNx.Host.Domain/ValueObjects/TestItemId.cs`
- Enums：`TestItemEnums.cs`（`TestGroup`、`TestItemStatus`、`RequirementGroupRole`、`RequirementMissingPolicy`）
- Application：`TestItemService` / `ITestItemService`、`ITestItemRepository`、`TestItemContracts`
- Infrastructure：`TestItemConfiguration`、`TestItemRepository`
- SQL：`database/schema-v1.sql`（Phase 3 追加三张表）
- EF Migration：`Persistence/Migrations/*_InitialHostSchema.cs`

## 1. 聚合定位

`TestItem` 是测试项的输出需求契约聚合：

- 保存测试项基本信息（Id、英文/中文名、描述、测试分组、是否可行、状态）；
- 持有 `RequirementGroup`（需求组）集合，每个需求组可带条件激活表达式 JSON 占位；
- 每个需求组持有 `TestItemParameterRequirement` 集合；
- 需求项**只引用**全局参数目录的 `ParamDefinition.ParamName`，不重复定义类型/单位/精度等 schema；
- 需求组/需求项属于 `TestItem` 聚合内 owned 实体，通过 `TestItem` 的方法维护不变式。

## 2. 领域模型

### 2.1 `TestItemId`

- 规范测试项编码（去首尾空白），最大长度 64；
- 比较/哈希忽略大小写；
- 创建后作为聚合身份不可变。

### 2.2 `TestItem` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | `TestItemId` | 测试项编码 |
| `NameEn` | string | 英文名，非空最大 256 |
| `NameChn` | string | 中文名，非空最大 256 |
| `Description` | string? | 描述，最大 2000 |
| `Group` | `TestGroup` | `Physics / Wet / Flame / Fiber / Chemistry` |
| `IsFeasible` | bool | 是否在能力范围内 |
| `Status` | `TestItemStatus` | `Draft / Active / Deprecated / Superseded / Pending / Archived` |
| `RequirementGroups` | `IReadOnlyList<RequirementGroup>` | 需求组集合（owned） |
| 审计字段 | — | `CreatedAtUtc / UpdatedAtUtc / CreatedBy / UpdatedBy / RowVersion` |

### 2.3 `RequirementGroup` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | owned 实体主键（领域创建时生成） |
| `GroupKey` | string | 组 Key，测试项内唯一（忽略大小写），最大 64 |
| `DisplayName` | string? | 展示名，最大 256 |
| `Role` | `RequirementGroupRole` | `Result / Preparation / Input / Other` |
| `ActivationConditionJson` | string? | 条件激活表达式 JSON 占位（复用 Core 条件 AST；Phase 3 只保存/校验长度，不执行） |
| `RequiredCapabilities` | `IReadOnlyList<string>` | 本组激活时所需的能力槽位（如 `PreWashProcedure`），最大 64、忽略大小写去重；P8-04 能力提供者选择输入 |
| `Requirements` | `IReadOnlyList<TestItemParameterRequirement>` | 组内参数需求集合（owned） |

### 2.4 `TestItemParameterRequirement` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | owned 实体主键 |
| `ParamName` | string | 引用 `ParamDefinition.ParamName`，不可变，最大 128 |
| `IsRequired` | bool | 是否必填 |
| `MissingPolicy` | `RequirementMissingPolicy` | `RequireInput / UseSupplementRule / UseDefault / FailValidation` |
| `DefaultValue` | object? | 常量默认值；仅 `UseDefault` 允许且必须非 null |
| `SourcePreference` | string? | 多生产者/多标准冲突时的首选作用域标识（可选，最大 128） |

### 2.5 不变式与行为

- 名称/描述/组 Key/展示名/激活 JSON/首选作用域长度校验；
- 枚举值必须已定义；
- 测试项内 `GroupKey` 唯一（忽略大小写）；
- 需求组内 `ParamName` 唯一（忽略大小写）；
- `MissingPolicy = UseDefault` 时 `DefaultValue` 必须非 null；其他策略时不允许设置 `DefaultValue`；
- `TestItem` API：
  - `Create(...)`、`UpdateBasicInfo(...)`、`ChangeStatus(...)`
  - `AddRequirementGroup / UpdateRequirementGroup / RemoveRequirementGroup / FindRequirementGroup / GetRequirementGroup`
  - `AddRequirement / UpdateRequirement / SetRequirement / RemoveRequirement`（便捷委托到组）

## 3. 应用层用例

`TestItemService`（`ITestItemService`）：

| 方法 | 行为 |
|---|---|
| `CreateAsync(CreateTestItemCommand)` | 创建测试项；标识重复返回 `HOST_ALREADY_EXISTS` |
| `UpdateAsync(UpdateTestItemCommand)` | 更新基本信息 |
| `ChangeStatusAsync(testItemId, status)` | 变更状态 |
| `GetAsync(testItemId)` | 查询测试项与需求组/需求 DTO |
| `AddRequirementGroupAsync` | 添加需求组 |
| `UpdateRequirementGroupAsync` | 更新需求组元数据 |
| `RemoveRequirementGroupAsync` | 移除需求组 |
| `SetRequirementAsync` | 新增/更新需求项；校验引用参数存在且 `Active` |
| `RemoveRequirementAsync` | 移除需求项 |

错误码：

- `HOST_NOT_FOUND`：测试项/需求组/需求项/引用的 ParamDefinition 不存在；
- `HOST_ALREADY_EXISTS`：测试项已存在；
- `HOST_DOMAIN_RULE_VIOLATION`：领域不变式校验失败，或引用参数定义非 Active；
- `HOST_INVALID_REQUEST`：命令为空。

> 变更 owned 子集合后服务调用 `_repository.Update(entity)` 标记聚合根已修改，确保保存时审计 `UpdatedAtUtc` 正确更新。

## 4. 数据库与 Infrastructure 映射

表（schema `odm_nx_host`）：

### 4.1 `test_items`

| 列 | 类型 | 说明 |
|---|---|---|
| `test_item_id` | `nvarchar(64)` PK | `TestItemId` ↔ string |
| `name_en` / `name_chn` | `nvarchar(256)` NOT NULL | |
| `description` | `nvarchar(2000)` NULL | |
| `test_group` | `nvarchar(32)` NOT NULL | 枚举字符串 |
| `is_feasible` | `bit` NOT NULL | |
| `status` | `nvarchar(32)` NOT NULL | 枚举字符串 |
| `created_at_utc` / `updated_at_utc` | `datetime2` | UTC 转换器 |
| `created_by` / `updated_by` | `nvarchar(128)` NULL | |
| `row_version` | `rowversion` | 并发令牌 |

### 4.2 `test_item_requirement_groups`

| 列 | 类型 | 说明 |
|---|---|---|
| `id` | `uniqueidentifier` PK | owned 实体 Id |
| `group_key` | `nvarchar(64)` NOT NULL | |
| `display_name` | `nvarchar(256)` NULL | |
| `role` | `nvarchar(32)` NOT NULL | 枚举字符串 |
| `activation_condition_json` | `nvarchar(max)` NULL | JSON 占位 |
| `required_capabilities` | `nvarchar(max)` NOT NULL | JSON 字符串数组（迁移 `AddCapabilityProviderSelection`） |
| `test_item_id` | `nvarchar(64)` NOT NULL | FK → `test_items.test_item_id`，级联删除 |

索引：`UX_test_item_requirement_groups_test_item_group_key (test_item_id, group_key)` 唯一。

### 4.3 `test_item_parameter_requirements`

| 列 | 类型 | 说明 |
|---|---|---|
| `id` | `uniqueidentifier` PK | owned 实体 Id |
| `param_name` | `nvarchar(128)` NOT NULL | 逻辑引用 `param_definitions.param_name`（跨聚合不建 FK，由应用层校验） |
| `is_required` | `bit` NOT NULL | |
| `missing_policy` | `nvarchar(32)` NOT NULL | 枚举字符串 |
| `default_value` | `nvarchar(max)` NULL | JSON 文本 ↔ 任意 CLR 值（读取归一化） |
| `source_preference` | `nvarchar(128)` NULL | |
| `requirement_group_id` | `uniqueidentifier` NOT NULL | FK → `test_item_requirement_groups.id`，级联删除 |

索引：
- `IX_test_item_parameter_requirements_param_name (param_name)`；
- `UX_test_item_parameter_requirements_group_param_name (requirement_group_id, param_name)` 唯一。

EF 关系说明：`RequirementGroup` 与 `TestItemParameterRequirement` 以 owned 集合映射，读取测试项时自动包含需求组与需求项；修改子集合后由服务标记聚合根 Update。

## 5. 与旧宿主模型的对应关系

| 旧宿主 | 新宿主 Phase 3 处理 |
|---|---|
| 旧 `TestItem`（Id/NameEn/NameChn/Description/Group/IsFeasible/Status） | 新 `TestItem` 基本字段一对一对应（状态枚举取值沿用旧语义） |
| 旧 `TestItem.ParamRequireDefinitions`（`ParamRequireDefinition`） | 迁移到需求项 `TestItemParameterRequirement`（ParamName/IsRequired/默认值） |
| 旧 `ParamRequireDefinition.ParamTypeName` | 不再迁移为需求类型；统一由 `ParamDefinition.ValueType` 定义 |
| 旧 `ParamRequireDefinition.UniversalDefault` | 映射为需求项 `UseDefault` + `DefaultValue`（具体策略在迁移阶段确认） |
| 旧 `ParamRequireDefinition.StandardDefaults`（按 `StandardType` 枚举 key） | 不再存于需求项；后续迁移到对应标准/绑定作用域默认值或显式需求策略（Phase 4/5/6 继续收敛） |
| 旧 `ParamRequireDefinition.IsApplicableTo(StandardType)` / `GetParamDefaults` | 后续由 `RequirementGroup` 激活条件 / `ApplicabilityPolicy` / `StandardParameterContribution` 取代（Phase 6 策略） |
| 旧 `TestItem.GetRequiredParamNames` | 由 `RequirementGroups → Requirements` 扁平查询替代（仅激活的组） |

> 旧数据导入与差异核对在 Phase 8 进行；本阶段不直接读取旧库。

## 6. 测试覆盖

- Domain：创建/校验、基本更新/状态、需求组 CRUD/重复保护、需求项 CRUD/重复保护/缺失策略与默认值一致性；
- Application：测试项创建/重复、更新、状态、需求组、需求项（含参数存在且 Active 校验）、移除；
- Infrastructure：owned 需求组/需求项 EF 保存与读取往返、默认值 JSON 归一化、审计时间更新、按标识存在性。

## 7. 尚未包含（后续阶段）

- 需求组激活条件/RequirementPolicy 实际求值（Phase 6/7）；
- `ParamDefinition` 变更对需求引用的影响分析；
- 旧 TestItem/ParamRequireDefinition 导入器（Phase 8）；
- API/UI。

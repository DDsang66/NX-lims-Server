# 04 买家与套餐聚合：`Buyer` / `BuyerPackage` / `PackageItemLine`

对应阶段：**Phase 5**。
对应代码：

- Domain：`src/OdmNx.Host.Domain/Aggregates/Buyers/Buyer.cs`、`BuyerPackage.cs`、`PackageItemLine.cs`、`BuyerManualPolicy.cs`、`BuyerValidation.cs`
- ValueObjects：`BuyerIds.cs`（`BuyerId`、`BuyerPackageId`、`BuyerPackageLineId`）
- Enums：`BuyerEnums.cs`（`PackageSelectionPolicyMode`、`BuyerManualPolicyType`）
- Application：`BuyerService` / `IBuyerService`、`IBuyerRepository`、`BuyerContracts`
- Infrastructure：`BuyerConfiguration`、`BuyerRepository`
- SQL：`database/schema-v1.sql`（Phase 5 追加 4 张表）
- EF Migration：`Persistence/Migrations/*_AddBuyersAndPackages.cs`

## 1. 聚合定位

Phase 5 建立买家配置模型，对应“买家 manual 不是单一套餐”的业务现实：

- **`Buyer`** 聚合根：基本信息、默认多套餐选择策略、套餐集合、买家 manual 策略/覆盖规则集引用集合；
- **`BuyerPackage`**（owned 实体）：套餐标识、兼容展示 `MenuName` / `PackageCode`、版本、状态与套餐行集合；
- **`PackageItemLine`**（owned 实体）：把套餐绑定到 `TestItem` / `StandardFamily` / `Standard` 目标（至少一个），声明规则集引用、优先级、默认行标记；
- **`BuyerManualPolicy`**（owned 实体）：买家 manual 的三类配置引用统一建模：
  - `RequirementPolicy`（条件激活/控制输出，如是否需要预洗）；
  - `ApplicabilityPolicy`（N/A / 适用性条件）；
  - `OverrideRuleSet`（字段/限值覆盖与定制）。

本阶段只负责配置、引用与校验；规则集发布映射在 Phase 6，运行时套餐选择（`PackageSelection`）与冲突裁决在 Phase 7。

## 2. 领域模型

### 2.1 标识与枚举

- `BuyerId / BuyerPackageId / BuyerPackageLineId`：继承 `ScopeId`，最大 64、忽略大小写、不同类型不相等；
- `PackageSelectionPolicyMode`：`ExplicitPick / Priority / EquivalentDedupe / ConflictError`；
  - **已确认默认**：`ConflictError`（多套餐同 item 冲突暴露，不静默取第一个；人工手选属于最外层交互，后续实现）；
- `BuyerManualPolicyType`：`RequirementPolicy / ApplicabilityPolicy / OverrideRuleSet`。

### 2.2 `Buyer` 字段与行为

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` / `Code` | `BuyerId` / string | 买家编码 |
| `Name` | string | 最大 256 |
| `Description` | string? | 最大 2000 |
| `Status` | `ScopeStatus` | 默认 Draft |
| `DefaultPackageSelectionPolicy` | `PackageSelectionPolicyMode` | 默认 `ConflictError` |
| `Packages` | `IReadOnlyList<BuyerPackage>` | 套餐集合（owned） |
| `ManualPolicies` | `IReadOnlyList<BuyerManualPolicy>` | manual 策略引用集合（owned） |
| 审计字段 | — | UTC 审计 + RowVersion |

方法：`Create`、`UpdateBasicInfo`、`ChangeStatus`、`Add/Update/Remove/Find/GetPackage`、`Add/Update/RemovePackageLine`、`FindPackageLine`、`Add/Update/Remove/Find/GetManualPolicy`。

### 2.3 `BuyerPackage` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | owned 实体主键（内部） |
| `PackageId` | `BuyerPackageId` | 业务标识，买家内唯一 |
| `MenuName` | string? | 兼容/展示名称（旧 MenuName），最大 256 |
| `PackageCode` | string? | 套餐编码，最大 64 |
| `Version` | string | 默认 `"1.0"`，最大 64 |
| `Status` | `ScopeStatus` | 默认 Draft |
| `Lines` | `IReadOnlyList<PackageItemLine>` | 套餐行集合 |

### 2.4 `PackageItemLine` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | owned 实体主键（内部） |
| `LineId` | `BuyerPackageLineId` | 套餐行业务标识，套餐内唯一 |
| `TestItemId?` | `TestItemId?` | 目标测试项 |
| `StandardFamilyId?` | `StandardFamilyId?` | 目标标准族 |
| `StandardId?` | `StandardId?` | 目标标准 |
| `RuleSetRef?` | string? | 套餐行规则集引用占位（Phase 6） |
| `Priority?` | int? | 优先级（>= 0） |
| `IsDefault` | bool | 是否默认行 |
| `Description?` | string? | 描述 |
| `CapabilityBindings` | `IReadOnlyList<CapabilityProviderBinding>` | 能力槽位 → 提供者引用绑定（如 `PreWashProcedure → Standard:ISO-6330`），同一能力唯一；P8-04 |

不变式：`TestItemId / StandardFamilyId / StandardId` 至少一个非空；`LineId` 套餐内唯一；`Priority` 非负；能力绑定能力名不能为空/重复且引用最大 160。

### 2.5 `BuyerManualPolicy` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | owned 实体主键（内部） |
| `PolicyKey` | string | 策略 Key，买家内唯一，最大 64 |
| `PolicyType` | `BuyerManualPolicyType` | 三类策略 |
| `RuleSetRef` | string | 规则集引用（必填，最大 128，Phase 6 映射） |
| `TargetScope?` | string? | 可选目标作用域（如 TestItem/StandardFamily 标识），最大 128 |
| `TargetParameters` | `IReadOnlyList<string>` | 覆盖目标参数集合（去重、忽略大小写） |
| `IsEnabled` | bool | 是否启用 |

> 当前 `PackageItemLine` 的 `RequirementOverrides` 尚未单独实体化；需求级覆盖将由后续 Phase 6/7 的 `RequirementPolicy/ApplicabilityPolicy` 与 `BuyerManualPolicy` 作用域解析衔接，避免在 Phase 5 过早固化重复的需求结构。

## 3. 应用层用例

`BuyerService`（`IBuyerService`）：

| 方法 | 行为 |
|---|---|
| `CreateAsync` | 创建买家；重复 BuyerId 返回 `HOST_ALREADY_EXISTS` |
| `UpdateAsync` | 更新名称/描述/默认套餐选择策略 |
| `ChangeStatusAsync` | 变更买家状态 |
| `GetAsync` | 查询买家与套餐/策略 DTO |
| `AddPackageAsync` / `UpdatePackageAsync` / `RemovePackageAsync` | 套餐 CRUD |
| `AddPackageLineAsync` / `UpdatePackageLineAsync` / `RemovePackageLineAsync` | 套餐行 CRUD；校验目标 TestItem/StandardFamily/Standard 存在 |
| `AddManualPolicyAsync` / `UpdateManualPolicyAsync` / `RemoveManualPolicyAsync` | 买家策略 CRUD；校验 `TargetParameters` 引用参数存在且 `Active` |

错误码沿用 `HostErrorCodes`；变更 owned 子集合后调用 `_repository.Update(entity)` 标记聚合根，保证审计时间更新。

## 4. 数据库与 Infrastructure 映射

新增 4 张表：

| 表 | 说明 |
|---|---|
| `buyers` | 主键 `buyer_id nvarchar(64)`；`default_package_selection_policy nvarchar(32)`；审计 + RowVersion |
| `buyer_packages` | 主键内部 `id uniqueidentifier`；业务键 `package_id nvarchar(64)`；FK `buyer_id` → `buyers`，级联删除；唯一索引 `(buyer_id, package_id)` |
| `buyer_package_lines` | 主键内部 `id`；`line_id nvarchar(64)`；目标 `test_item_id / standard_family_id / standard_id` 可空（逻辑引用，无 FK）；`rule_set_ref`、`priority`、`is_default`、`description`、`capability_bindings nvarchar(max)` JSON 数组；FK `buyer_package_id` → `buyer_packages`，级联删除；唯一索引 `(buyer_package_id, line_id)` |
| `buyer_manual_policies` | 主键内部 `id`；`policy_key nvarchar(64)`、`policy_type nvarchar(32)`、`rule_set_ref nvarchar(128)`、`target_scope nvarchar(128)` null、`target_parameters nvarchar(max)` JSON 数组、`is_enabled bit`；FK `buyer_id` → `buyers`，级联删除；唯一索引 `(buyer_id, policy_key)` |

约定：

- 套餐/套餐行/策略为 Buyer 聚合内 owned 实体，读取 Buyer 自动包含；
- 目标引用均为跨聚合逻辑引用，不建 FK，由应用层校验存在性；
- `TargetParameters` JSON 列在读取时归一化为普通字符串列表；
- `MenuName` 保留为兼容/展示字段，新逻辑通过套餐/套餐行与 `Manual.SelectedPackage / Manual.Selections` 结构化上下文表达（见设计文档 §2.15）。

## 5. 与旧宿主模型的对应关系

| 旧宿主 | 新宿主 Phase 5 处理 |
|---|---|
| 旧 `Buyer` / `BuyerCode` | 新 `Buyer`（Id/Code/Name/Status） |
| 旧 `formula_buyer` / `paramstructure_buyer` / `Formula.BuyerIds` / `ParamStructure.BuyerIds` | 迁移为 `BuyerPackage` + `PackageItemLine`（目标 TestItem/StandardFamily/Standard + RuleSetRef 占位） |
| 旧买家层在 `ParamGenerationUseCaseService` 中“buyer 公式优先执行”的硬编码顺序 | 迁移为 Buyer/套餐行作用域规则集 + 来源优先级（Phase 7 解析），不再依赖代码顺序 |
| 旧套餐 `MenuName` 单标量、隐式“多套餐逻辑相同取一” | 新 `BuyerPackage.MenuName` 仅兼容展示；多套餐冲突默认 `ConflictError`，`EquivalentDedupe` 为显式配置 |
| 旧买家 manual 自定义逻辑/限值覆盖 | 新 `BuyerManualPolicy`（RequirementPolicy / ApplicabilityPolicy / OverrideRuleSet 引用） |
| 现有线上简单买家逻辑 | 保留并作为影子验证基线，差异在 Phase 8 登记 |

## 6. 测试覆盖

- Domain：买家创建/更新/状态、套餐 CRUD/重复保护、套餐行目标与唯一性/优先级、策略 CRUD 与目标参数归一化；
- Application：买家创建/重复、套餐/套餐行（目标存在校验）、策略（参数 Active 校验）、更新/移除；
- Infrastructure：Buyer + 套餐 + 套餐行 + 策略 EF 保存/读取往返（含值对象转换、JSON 目标参数、审计更新）。

## 7. 尚未包含（后续阶段）

- `PackageSelection` 运行时选择与冲突裁决（Phase 7）；
- `RuleSetPublication` 映射与买家策略规则集发布（Phase 6）；
- 买家 manual 策略对应 Core 规则集的实际求值与 N/A/预洗条件执行（Phase 6/7）；
- 旧买家套餐/规则迁移与影子验证（Phase 8）；
- 多套餐人工手选交互（最外层 UI/交互，后续）。

# 03 参数作用域聚合：`Standard` / `StandardFamily` / `ProcedureProfile`

对应阶段：**Phase 4**。
对应代码：

- Domain：`src/OdmNx.Host.Domain/Aggregates/ParameterScopes/Standard.cs`、`StandardFamily.cs`、`ProcedureProfile.cs`、`StandardParameterContribution.cs`、`ScopeValidation.cs`
- ValueObjects：`ScopeIds.cs`（`StandardId`、`StandardCode`、`StandardFamilyId`、`ProcedureProfileId`）
- Enums：`ScopeEnums.cs`（`ScopeStatus`）
- Application：`StandardService` / `StandardFamilyService` / `ProcedureProfileService`、仓储端口、DTO/Command
- Infrastructure：`StandardConfiguration`、`StandardFamilyConfiguration`、`ProcedureProfileConfiguration`、`ParameterScopeConfigurationHelpers`、`ParameterScopeRepositories.cs`
- SQL：`database/schema-v1.sql`（Phase 4 追加 6 张表）
- EF Migration：`Persistence/Migrations/*_AddParameterScopes.cs`

## 1. 聚合定位

Phase 4 建立“参数生产作用域”配置模型：

- **`Standard`**：具体标准/方法的作用域，声明角色（TestMethod / Preparation 等）、所属标准族（可选）、可提供能力、参数贡献与规则集引用占位；
- **`StandardFamily`**：标准族分组，可声明族级角色、能力与参数贡献；
- **`ProcedureProfile`**：无对应标准、按机型和程序转换参数的设备/程序配置作用域（如 Miele 机）；
- **`StandardParameterContribution`**：owned 实体，声明作用域“能产出哪些参数”、是否默认生产者、优先级、是否 sealed 与依赖输入；具体计算由规则集快照实现，本阶段不包含规则集。

三者的共同设计原则：

- 只声明“谁可产出什么”，不保存参数类型/单位（统一引用 `ParamDefinition.ParamName`）；
- 贡献声明和后续规则集快照发布之间会做一致性校验（Phase 6）；
- 需要条件化选择时，由宿主 Application 的 `EvaluationPlanResolver`（Phase 7）按能力/提供者与优先级解析。

## 2. 领域模型

### 2.1 作用域标识值对象

- `StandardId`、`StandardFamilyId`、`ProcedureProfileId`：均继承 `ScopeId`，去首尾空白、最大长度 64、比较忽略大小写；
- `StandardCode`：人工可读标准编号（如 `ISO 12945-1:2020`），最大长度 128，与系统标识 `StandardId` 分离（`StandardId` 例如 `SFL_NB_CFT_10004`）；
- 不同类型 Id 不相等（避免不同作用域类型混用）。

### 2.2 枚举

- `ScopeStatus`：`Draft / Active / Deprecated / Superseded / Pending / Archived`。

### 2.3 `Standard` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | `StandardId` | 系统定义的稳定标识（如 `SFL_NB_CFT_10004`；创建后不可变） |
| `Code` | `StandardCode` | 人工可读标准代码（如 `ISO 12945-1:2020`） |
| `Name` | string | 名称，最大 256 |
| `Description` | string? | 描述，最大 2000 |
| `FamilyId` | `StandardFamilyId?` | 所属标准族（逻辑引用，不建跨聚合 FK） |
| `RuleSetRef` | string? | 规则集引用占位（Phase 6 映射到版本化快照） |
| `Status` | `ScopeStatus` | 默认 `Draft` |
| `ProvidedCapabilities` | `IReadOnlyList<string>` | 可提供能力，如 `PreWashProcedure` |
| `ProvidedParameters` | `IReadOnlyList<StandardParameterContribution>` | 参数贡献（owned） |
| 审计字段 | — | UTC 审计 + RowVersion |

### 2.4 `StandardFamily` 字段

与 Standard 类似：`Id`（`StandardFamilyId`）、`Code => Id.Value`、`Name`、`Description`、`RuleSetRef`、`Status`、`ProvidedCapabilities`、`ProvidedParameters`、审计字段；无 `FamilyId`、无 `Role` 字段。

### 2.5 `ProcedureProfile` 字段

与 StandardFamily 类似：`Id`（`ProcedureProfileId`）、`Name`、`Description`、`RuleSetRef`、`Status`、`ProvidedCapabilities`、`ProvidedParameters`、审计字段；无 `Role` 字段。

### 2.6 `StandardParameterContribution` 字段（owned）

| 属性 | 类型 | 说明 |
|---|---|---|
| `Id` | Guid | owned 实体主键 |
| `ParamName` | string | 引用 `ParamDefinition.ParamName`，最大 128，不可变 |
| `IsDefaultProducer` | bool | 同参数多生产者时是否默认主生产者 |
| `Priority` | int? | 多生产者竞争默认优先级，null 或 >= 0 |
| `IsSealed` | bool | 该作用域产出此参数时是否作为 sealed 终值（P8-03） |
| `RequiredInputs` | `IReadOnlyList<string>` | 依赖输入/参数名集合（去重、忽略大小写，最大 128/项） |

### 2.7 行为与不变式

- 名称/描述/规则集引用/能力/参数名/依赖输入长度与空值校验；
- 能力集合归一化去重（忽略大小写）；
- 同一作用域范围内同一 `ParamName` 只有一个贡献声明：`SetContribution` 按 `ParamName` 新增或更新；
- `Priority` 非空时必须 >= 0；
- 状态、角色枚举必须已定义。

## 3. 应用层用例

每个作用域提供一个应用服务：

- `StandardService`（`IStandardService`）：
  - `CreateAsync`（校验标准族存在）、`UpdateAsync`（更新基本信息与能力，校验标准族存在）、`ChangeStatusAsync`、`GetAsync`；
  - `SetContributionAsync`（校验参数定义存在且 `Active`）、`RemoveContributionAsync`；
- `StandardFamilyService`：Create/Update/ChangeStatus/Get/SetContribution/RemoveContribution；
- `ProcedureProfileService`：Create/Update/ChangeStatus/Get/SetContribution/RemoveContribution；
- 错误码沿用 `HostErrorCodes`（`HOST_NOT_FOUND`、`HOST_ALREADY_EXISTS`、`HOST_DOMAIN_RULE_VIOLATION`、`HOST_INVALID_REQUEST`）；
- 变更 owned 贡献集合后调用 `_repository.Update(entity)` 标记聚合根已修改，确保审计时间更新。

## 4. 数据库与 Infrastructure 映射

六张表（schema `odm_nx_host`）：

| 表 | 说明 |
|---|---|
| `standards` | 主键 `standard_id nvarchar(64)`；`family_id nvarchar(64) NULL`（逻辑引用，无 FK） |
| `standard_families` | 主键 `standard_family_id nvarchar(64)` |
| `procedure_profiles` | 主键 `procedure_profile_id nvarchar(64)` |
| `standard_parameter_contributions` | owned 表，FK `standard_id` → `standards`，级联删除 |
| `standard_family_parameter_contributions` | owned 表，FK `standard_family_id` → `standard_families`，级联删除 |
| `procedure_profile_parameter_contributions` | owned 表，FK `procedure_profile_id` → `procedure_profiles`，级联删除 |

公共约定：

- `provided_capabilities`、`required_inputs` 以 JSON 数组列存储（`nvarchar(max)`，非空，空集合写 `[]`）；
- 角色/状态以字符串枚举存储；
- 贡献表唯一索引 `(owner_id, param_name)` 防止同作用域重复声明，另有 `param_name` 普通索引供查询；
- 审计字段/RowVersion 约定与 Phase 1 一致；
- 贡献 `ParamName` 是跨聚合逻辑引用，不建到 `param_definitions` 的 FK，由应用层校验存在且 Active。

EF 配置通过 `ParameterScopeConfigurationHelpers` 复用 owned 贡献表与审计/能力字段配置；各作用域配置分别映射独立表。

## 5. 与旧宿主模型的对应关系

| 旧宿主 | 新宿主 Phase 4 处理 |
|---|---|
| 旧 `Standard` | 新 `Standard`（Id/Code/Name/Status 对应；补充 Capabilities/Contribution 声明） |
| 旧 `StandardFamily` | 新 `StandardFamily`（族级分组、能力、参数贡献） |
| 旧 `ParamStructure` 中 `ParamName` / `FormulaId` / `EngineLayer` / `IsEligibleAsCondition` 等 | 逐步拆解：`ParamName` 成为贡献声明的 `ParamName`；作用域与层级语义由 `Role`/`ScopeType`/`StandardFamilyId` 承接；规则逻辑进入 Phase 6 的 `RuleSetPublication`；调度层级不再由作用域角色决定 |
| 旧 `Formula` | 后续由作用域规则集发布快照引用替代（Phase 6） |
| 旧 `ParamRule`（按 Structure/Formula 查） | 后续迁移到作用域规则集快照；本阶段先记录生产声明与规则集引用占位 |
| 旧 `ParamStructure.IsEligibleAsCondition` | 后续由需求/策略/来源优先级控制，进入待迁移差异清单（Phase 8） |
| Miele 等无标准机型转换 | 新 `ProcedureProfile` 作用域，贡献声明洗涤相关参数，规则集引用在 Phase 6 发布 |

> 本阶段不读取旧库，不做旧数据迁移；Phase 8 统一做导入与差异登记。

## 6. 测试覆盖

- Domain：`Standard` 创建/能力去重/贡献 upsert/移除/更新/状态/非法参数；`StandardFamily`、`ProcedureProfile` 行为与 Id 类型隔离；
- Application：标准族/标准/设备配置创建与贡献声明（含参数定义 Active 校验、标准族存在性校验）、状态流转、能力更新、移除贡献；
- Infrastructure：三作用域及贡献表 EF 保存/读取往返（能力 JSON、依赖输入 JSON、`FamilyId` 值对象转换、权重/默认生产者）。

## 7. 尚未包含（后续阶段）

- 规则集发布快照与贡献目标校验（Phase 6）；
- 能力提供者选择与依赖 DAG 编排（Phase 7）；
- 买家 manual / BuyerPackage 作用域（Phase 5）；
- 旧 `Standard/StandardFamily/Formula/ParamStructure/ParamRule` 迁移（Phase 8）。

# 01 参数定义聚合：`ParamDefinition`

对应阶段：**Phase 2**。
对应代码：

- Domain：`src/OdmNx.Host.Domain/Aggregates/ParamDefinitions/ParamDefinition.cs`
- ValueObject：`src/OdmNx.Host.Domain/ValueObjects/ParamDefinitionId.cs`
- Enums：`ParamValueType`、`ParamDefinitionStatus`
- Application：`ParamDefinitionService`、`IParamDefinitionRepository`、`ParamDefinitionContracts`
- Infrastructure：`ParamDefinitionConfiguration`、`ParamDefinitionRepository`
- SQL：`database/schema-v1.sql`

## 1. 聚合定位

`ParamDefinition` 是全局参数目录（参数总表），是“参数是什么”的**唯一权威定义**：

- 只保存参数的名称、抽象值类型、单位、精度、展示名、描述、允许值、生命周期状态；
- **不保存**标准/测试项/买家专属的默认值、限值或计算规则（这些属于需求、贡献、策略或规则集作用域）；
- 后续所有聚合（`TestItemParameterRequirement`、`StandardParameterContribution`、`PackageItemLine`、规则动作、解析结果等）**只能引用 `ParamName`**，不得各自重新定义参数类型。

## 2. 领域模型

### 2.1 `ParamDefinitionId`

- 以规范化后的参数名（去首尾空白）为值；
- 最大长度 128；
- 比较与哈希忽略大小写（`OrdinalIgnoreCase` 语义）；
- 创建后视为不可变身份（参数改名视为废弃旧定义 + 新建新定义）。

### 2.2 `ParamDefinition` 字段

| 属性 | 类型 | 说明 |
|---|---|---|
| `ParamName` | string | 即 `Id.Value`，创建后不可变 |
| `ValueType` | `ParamValueType` | 抽象值类型：`String / Number / Boolean / Date / List / Object` |
| `Unit` | string? | 单位（如 ℃、mm、%），最大 64 |
| `Precision` | int? | 小数位数，范围 0..28 |
| `DisplayName` | string | 展示名；未提供时回退为 `ParamName`，最大 256 |
| `Description` | string? | 说明，最大 2000 |
| `AllowedValues` | `IReadOnlyList<object?>` | 允许值（只读视图），空集合表示未限制；存储为 JSON 数组 |
| `Status` | `ParamDefinitionStatus` | `Draft / Active / Deprecated` |
| 审计字段 | — | `CreatedAtUtc / UpdatedAtUtc / CreatedBy / UpdatedBy / RowVersion`（来自 `AuditableAggregateRoot`） |

### 2.3 不变式与行为

- 参数名非空、去空白后长度 ≤ 128；
- `ValueType` 必须为已定义枚举值；
- `Precision` 非空时必须在 0..28；
- `AllowedValues` 不允许包含 null；
- 创建后状态为 `Draft`；
- `UpdateDetails(...)`：
  - `Draft / Active` 可更新；
  - `Deprecated` 抛出 `DomainException`（`PARAM_DEFINITION_DEPRECATED`）；
  - 参数名不可修改；
- `Activate()`：`Draft → Active`，`Active` 幂等，`Deprecated` 抛出领域异常；
- `Deprecate()`：任意状态 → `Deprecated`，幂等；
- `IsActive` 表示当前是否 `Active`，供后续配置校验判断是否可被新配置引用。

## 3. 应用层用例

`ParamDefinitionService`（实现 `IParamDefinitionService`）：

| 方法 | 行为 |
|---|---|
| `CreateAsync(CreateParamDefinitionCommand)` | 校验参数名、重复检测（忽略大小写）、创建并保存；重复返回 `HOST_ALREADY_EXISTS` |
| `UpdateAsync(paramName, UpdateParamDefinitionCommand)` | 读取聚合 → 更新元数据 → 保存；不存在返回 `HOST_NOT_FOUND` |
| `ActivateAsync(paramName)` | 启用参数定义 |
| `DeprecateAsync(paramName)` | 废弃参数定义 |
| `GetAsync(paramName)` | 查询并返回 `ParamDefinitionDto` |

错误码（`HostErrorCodes`）：

- `HOST_ALREADY_EXISTS`：参数名已存在；
- `HOST_NOT_FOUND`：参数不存在；
- `HOST_DOMAIN_RULE_VIOLATION`：领域不变式校验失败（`Error.Details` 携带领域错误码）；
- `HOST_INVALID_REQUEST`：命令对象为空等请求问题。

> 注册：`AddHostApplicationServices()` 注册应用服务；`AddHostInfrastructure(connectionString)` 注册 `IParamDefinitionRepository` 实现。

## 4. Infrastructure 映射

表：`[odm_nx_host].[param_definitions]`

| 领域属性 | 列 | SQL 类型 | 转换/说明 |
|---|---|---|---|
| `Id` / `ParamName` | `param_name` | `nvarchar(128)` PK | 值对象 ↔ 字符串 |
| `ValueType` | `value_type` | `nvarchar(32)` | 枚举字符串 |
| `Unit` | `unit` | `nvarchar(64)` | nullable |
| `Precision` | `precision` | `int` | nullable，CHECK 0..28 |
| `DisplayName` | `display_name` | `nvarchar(256)` | required |
| `Description` | `description` | `nvarchar(2000)` | nullable |
| `AllowedValues` | `allowed_values` | `nvarchar(max)` | JSON 数组 ↔ `List<object?>`（非空，空集合写 `[]`），读取时归一化为普通 CLR 值 |
| `Status` | `status` | `nvarchar(16)` | 枚举字符串 |
| `CreatedAtUtc` | `created_at_utc` | `datetime2` | UTC 转换器 |
| `UpdatedAtUtc` | `updated_at_utc` | `datetime2` | nullable，UTC 转换器 |
| `CreatedBy` | `created_by` | `nvarchar(128)` | nullable |
| `UpdatedBy` | `updated_by` | `nvarchar(128)` | nullable |
| `RowVersion` | `row_version` | `rowversion` | 并发令牌 |

约定：

- 新数据库使用独立 schema `odm_nx_host`，数据库需为大小写不敏感排序规则（如 SQL Server 默认 `Latin1_General_CI_AS`），确保参数名唯一性与领域忽略大小写语义一致；
- `HostDbContext` 保存时自动填充 `CreatedAtUtc / UpdatedAtUtc`；
- `ParamDefinitionRepository` 实现聚合仓储并补充 `GetByNameAsync / ExistsByNameAsync`；
- SQL 建表脚本：`database/schema-v1.sql`（包含 schema 创建与 `param_definitions` 表；后续阶段会继续追加）；
- EF Core 迁移：`src/OdmNx.Host.Infrastructure/Persistence/Migrations/`（`InitialHostSchema` 包含当前全部表），使用 `ODM_NX_HOST_CONNECTION` 环境变量或 `HostDbContextDesignTimeFactory` 默认 LocalDB 连接执行。

## 5. 与旧宿主模型的对应关系

| 旧宿主 | 新宿主 Phase 2 处理 |
|---|---|
| `TestItem.ParamRequireDefinitions` 中的 `ParamRequireDefinition.ParamTypeName` | 不再作为参数类型来源；改为引用 `ParamDefinition` |
| `ParamStructure.Schema.RequiredParam` / `ParamDefinition` | 参数类型/单位/精度/展示等统一收敛到 `ParamDefinition`；`ParamStructure` 后续作为生产/编辑语义处理 |
| `ParamSchema.ConditionRequirements` 中字段名 | 后续仅引用 `ParamDefinition.ParamName` |
| `ParamLimitation` 中的值类型/允许值约束 | 允许值/精度进入全局参数定义；标准/买家特有数值限制保留在对应作用域配置 |
| 旧的测试项/结构/规则中的参数名字符串 | 后续迁移时需先核对并映射到本表（Phase 8 做旧数据导入与差异登记） |

## 6. 测试覆盖

- Domain：创建默认值、允许值拷贝、名称/精度/枚举/null 允许值校验、忽略大小写标识、更新/启用/废弃/废弃保护；
- Application：创建、重复检测、更新、启用、废弃、查询、错误码；
- Infrastructure：EF 映射保存/读取/更新往返（含允许值 JSON 归一化）、审计时间填充、按名称（忽略大小写）查询。

## 7. 尚未包含（后续阶段）

- 参数定义的导入/迁移脚本与旧数据核对（Phase 8）；
- 参数被需求/贡献/规则引用时的存在性与类型校验（Phase 3~6）；
- 参数变更影响分析（规则/需求引用检查）与历史版本；
- Web API/UI（后续外壳阶段）。

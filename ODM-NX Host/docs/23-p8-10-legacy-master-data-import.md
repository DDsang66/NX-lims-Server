# 23 P8-10 旧主数据导入基础版（P8-09 旧规则转换不实施）

对应阶段：**Phase 8 / P8-10 基础版已实现；P8-09 已确认不实施**。
相关文档：`docs/08-phase8-candidate-backlog.md`、`docs/19-legacy-web-host-integration.md`、`docs/21-p8-08-batch-evaluation.md`、`docs/22-p8-12-na-authorization.md`。

## 1. 已确认方向调整

当前策略是**旧架构与新 Host 并行，不把旧 ConditionPattern 规则迁移到新 Host**：

- 旧架构继续使用自己的 `ConditionPattern`、`ValueComparer`、`Formula`、`ParamRule`、`ParamEngineScheduler`；
- 新 Host 的新规则直接通过 Host 原生配置链路编写：`OdmNx.Host.Authoring` 的 DSL / 结构化 DTO / 规范 JSON，再经 `IRuleSetPublicationService` 校验、发布和激活；
- **P8-09（旧 `ConditionPattern` / `ValueComparer` → Core AST 转换器）不实施**；对应的旧 Shell 转换器已从代码中移除；
- P8-10 只保留可选的**旧主数据导入**：导入参数定义、测试项、标准/标准族、买家/套餐等基础配置；不导入旧 Formula / ParamRule / ConditionPattern。

## 2. 边界与总体链路

```text
旧数据库（NX-lims-Server 旧 DbContext 读取，只读）
    │
    ▼
旧 src 的 Host 外层 Shell（OdmNxShell/Migration）
  - 仅读取旧主数据表
  - 旧主数据 → Host 中性 ConfigurationImportRequest
    │
    ▼
ODM-NX Host Application
  IConfigurationImportService（DryRun / Apply / 报告）
    │
    ▼
ODM-NX Host Infrastructure → OdmNxHost 新数据库

新规则配置（独立链路）
旧 src 新配置 Shell / 前端配置页
    │ Host 原生 DSL / 规范 JSON / DTO
    ▼
Host Authoring → RuleSetPublication（校验/发布/激活）
```

边界：

- Host 不引用旧 `dbContext`、旧连接串、旧实体；不感知 `NX-lims` 数据库；
- 旧库只读，旧表不改；
- 旧规则语法不进入 Host；Host 不转换 ConditionPattern；
- 旧业务转换逻辑全部留在旧 Web 宿主的 `src/Application/Service/OdmNxShell/`（已加入架构守卫白名单）；
- 不建旧→新 ID 映射表，ID 严格按 Host 规范：`Trim`、忽略大小写、按 Host 最大长度限制，归一化冲突/超长作为导入错误或映射告警报告。

## 3. Host 侧：中性主数据导入服务

### 3.1 代码落点

| 文件 | 说明 |
|---|---|
| `src/OdmNx.Host.Application/Contracts/ConfigurationImportContracts.cs` | 中性导入请求、参数定义/测试项/标准/标准族/买家套餐/规则集发布 DTO、报告与稳定问题码 |
| `src/OdmNx.Host.Application/Interfaces/IConfigurationImportService.cs` | `DryRunAsync` / `ApplyAsync` 端口 |
| `src/OdmNx.Host.Application/Services/ConfigurationImportService.cs` | 校验、dry-run、幂等 apply、单工作单元保存 |
| `src/OdmNx.Host.Application/Extensions/HostApplicationServiceCollectionExtensions.cs` | 注册 `IConfigurationImportService` |
| `tests/OdmNx.Host.Infrastructure.Tests/ConfigurationImportServiceTests.cs` | dry-run/apply、幂等、重复 ID、无效实体/规则集、缺失标准族、发布内容冲突 |

### 3.2 导入内容

旧主数据导入 Shell 目前只填充：

- `ParamDefinition`（类型/显示名/单位/精度/允许值/状态）；
- `TestItem` + Base 需求组 + 参数需求（`RequireInput` / `UseDefault`）；
- `StandardFamily` / `Standard` + 参数贡献；
- `Buyer` + `BuyerPackage` + `PackageItemLine`；
- `RuleSetPublications` 保持空数组。

Host 的 `ConfigurationImportService` 本身仍保留 `RuleSetPublications` 导入能力，用于导入 Host 原生编写的规则集；它不再从旧 ConditionPattern 生成规则。

### 3.3 校验与报告语义

- 请求内同一集合按 Host 规范化 Key（去首尾空白、忽略大小写）检测重复，重复返回 `IMPORT_DUPLICATE_KEY`；
- 实体构造由 Host Domain 负责严格 ID/字段校验；失败返回 `IMPORT_INVALID_ENTITY`；
- 规则集发布（若调用方提供原生规则 JSON）先通过 `CoreRuleSetJson.ValidateRuleSet` 校验版本/结构/静态规则，再创建 `RuleSetPublication`；失败返回 `IMPORT_INVALID_RULESET`；
- 已存在目标：
  - 相同 Reference 且 `ContentHash` 相同的规则集发布 → 幂等跳过；
  - 相同 Reference 但内容不同 → `IMPORT_REFERENCE_CONFLICT`；
  - 目标作用域已有其他 Active 发布 → `IMPORT_ACTIVE_SCOPE_CONFLICT`；
  - 参数定义/测试项/标准/标准族/买家已存在 → 幂等跳过并标记 `SkippedExisting`；
- `DryRunAsync` 只构建计划并返回报告，不写库；
- `ApplyAsync` 存在任一 Error 时不写任何实体，返回 `CanApply=false` 的报告；无 Error 时在单次 `SaveChangesAsync` 中写入并返回 `AppliedCount`；
- 报告包含 `Items`（逐条状态）、`Issues`（问题码/消息/目标）与计数。

## 4. 旧 Web 侧：主数据导入 Shell

### 4.1 代码落点

| 文件 | 说明 |
|---|---|
| `src/Application/Contract/DTOs/OdmNxMigration/LegacyMigrationContracts.cs` | 旧 Web 对外迁移报告 DTO（不引用 Host 类型） |
| `src/Application/Interface/IOdmNxLegacyMigrationService.cs` | 旧 Web 迁移端口 |
| `src/Application/Service/OdmNxShell/Migration/LegacyToHostConfigurationMapper.cs` | 旧 `dbContext` 读取 + 旧主数据 → Host 中性导入请求 |
| `src/Application/Service/OdmNxShell/Migration/OdmNxLegacyMigrationService.cs` | 组合 mapper / Host `IConfigurationImportService`，合并映射告警 |
| `src/Application/Service/OdmNxShell/OdmNxShellServiceCollectionExtensions.cs` | `AddOdmNxLegacyShell()` |
| `src/Web API/OdmNx/OdmNxMigrationController.cs` | `POST /api/odm-nx/migration/dry-run`、`POST /api/odm-nx/migration/apply` |
| `Program.cs` | 组合根注册 `AddOdmNxLegacyShell()` |
| `ODM-NX Host/tests/.../ArchitectureBoundaryTests.cs` | 白名单扩展 `src/Application/Service/OdmNxShell/` |

### 4.2 旧主数据 → Host 映射

1. **参数定义**：汇总 `BasicItem.ParamRequireDefinition`、`BasicParamStructure.Schema.RequiredParam`、`BasicParamStructure.ParamName`；映射 `System.String/Decimal/Bool/DateTime/...` 到 Host `ParamValueType`；同名类型冲突产生 `LEGACY_PARAM_TYPE_CONFLICT` 告警。
2. **TestItem**：`BasicItem` → `TestItem`；`ParamRequireDefinition` → Base 需求组；`UniversalDefault` 非空且可解析时使用 `UseDefault`，否则 `RequireInput`；`StandardDefaults`（按 `StandardType` 的多默认值）新模型无法表达，输出 `LEGACY_STANDARD_SPECIFIC_DEFAULT_UNMAPPED` 告警。
3. **标准族/标准**：
   - `BasicStandardFamily` → `StandardFamily`（默认 Active，保留旧版本/生效日期到描述）；
   - `BasicStandard` → `Standard`（`IdStandard` 为 ID，`StandardCodeNameEn/StandardCode` 为名称，`StandardFamilyCodeId` 为 FamilyId）；
   - `BasicParamStructure` → 族参数贡献（`ParamName`、`RequiredInputs` 来自 `Schema.ConditionRequirements`、`IsEligibleAsCondition`）；
   - `AllowedValue` 暂不展开到全局 `ParamDefinition` 约束，输出 `LEGACY_ALLOWED_VALUE_UNMAPPED`。
4. **买家/套餐**：
   - `BasicBuyer` → `Buyer`（默认 Active；`IsIndividualTraveler` 新模型无对应字段，输出 `LEGACY_BUYER_INDIVIDUAL_TRAVELER_UNMAPPED` 告警）；
   - `BasicBuyerMenu` → `BuyerPackage`（MenuId 为 PackageId、MenuName、状态按旧 Status 名称映射、默认版本 `1.0`）；
   - `BasicMenuItem` → `PackageItemLine`（旧 Guid 作为 LineId，保留 TestItemId/StandardId、BuyerOwnName/Group 作为描述）；
   - `MenuItem.Requirement` 旧限值语法不自动转换，输出 `LEGACY_MENU_ITEM_REQUIREMENT_UNMAPPED` 告警；买家自定义名称/分组字段未映射为独立 Host 字段，输出 `LEGACY_MENU_ITEM_BUYER_MODIFIED_FIELDS`。

### 4.3 不迁移的内容

- 旧 `BasicFormula`、`BasicParamRule`、`FormulaStandardfamilies`、`FormulaBuyers` 不读取、不转换；
- 旧 `ConditionPattern` / `CompositeCondition` / `AssignMatches` / `ExpressionTemplate` 不生成 Host 规则；
- 旧 `ParamsturctureBuyers`（买家级参数结构）本轮不映射；
- 旧规则与新规则的关系由后续影子对比（P8-11）验证，不要求结构同构。

## 5. 使用方式

1. 确认 Host 新库 `OdmNxHost` 已建表（EF 迁移或 `database/schema-v1.sql`，不要混用）；
2. 启动旧 Web 宿主（已注册 Host Application/Infrastructure 与 `AddOdmNxLegacyShell()`）；
3. 先调用 dry-run：

```http
POST /api/odm-nx/migration/dry-run
```

检查返回的 `CanApply / Items / Issues / WarningCount / ErrorCount`；

4. 关键告警（未映射字段、重复/超长 ID、类型冲突、默认值解析失败）人工确认后，再调用：

```http
POST /api/odm-nx/migration/apply
```

`Apply` 存在 Error 时不会写入任何数据；无 Error 时写入 Host 新库，并逐条返回 `Applied/SkippedExisting`。

5. 新买家/新规则不走旧库迁移：通过旧 src 新配置 Shell 或 Host 原生配置链路，使用 Authoring DSL/JSON/DTO 编写规则并发布。

## 6. 已知限制（基础版）

- 仅迁移主数据，不迁移旧 Formula / ParamRule / ConditionPattern 规则；
- `MenuItem.Requirement`、`BuyerModified*` 字段未映射到独立 Host 字段；
- `ParamRequireDefinition.StandardDefaults`（按标准类型的默认值）未拆分表达；
- `ParamStructure.Schema.Limitations` / `AllowedValue` 未完整映射到全局 `ParamDefinition` 约束；
- `ParamsturctureBuyers` 买家级结构未映射；
- 旧 Buyer/Menu/参数/标准中的非法/重复 ID 由 Host 严格规范报告，不自动修复；
- 旧 Web Shell 映射器没有单独的历史数据库测试工程，目前以编译验证为主；Host 导入服务已有自动化测试。

## 7. 验证

- Host 测试：`ConfigurationImportServiceTests`（dry-run/apply、幂等、重复 ID、无效实体/规则集、缺失标准族、发布内容冲突）通过；当前共 **109** 个测试通过（Domain 24 / Authoring 6 / Application 12 / Infrastructure 67）。
- 旧 Web 宿主构建：0 错误（移除旧规则转换后的 Shell/Controller 与 Host DI 注册）。

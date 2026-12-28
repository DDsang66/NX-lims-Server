# 24 旧 Web Host 原生配置 Shell 链路

对应阶段：**Phase 8 / P8-10 后的配置链路补足（后端端口 + Adapter + HTTP API）**。
相关文档：`docs/19-legacy-web-host-integration.md`、`docs/23-p8-10-legacy-master-data-import.md`、`docs/26-frontend-implementation-guide.md`（前端实现指南）、`docs/27-cycle0-demo-walkthrough.md`（演示走查）、`docs/28-port-and-data-mapping-template.md`（资产与端口/数据映射模板）。

## 1. 定位

旧 Web `src` 中新增并行的 Host 原生配置 Shell，用于对接前端配置界面和实际业务用例验证：

- 旧业务/前端只依赖旧侧端口与旧侧 DTO；
- Adapter 将旧侧 DTO 转为 Host.Application Command，并调用 Host Application 服务；
- 不直接引用 `HostDbContext`、Host 仓储或 `OdmNx.Host.Domain` 聚合；
- 不转换旧 `ConditionPattern` / `Formula` / `ParamRule`；
- 配置写入的是 Host 新库 `OdmNxHost`，与旧数据库配置并行。

## 2. 后端组成

### 2.1 旧侧契约

| 文件 | 说明 |
|---|---|
| `src/Application/Contract/DTOs/OdmNxConfiguration/OdmNxConfigurationContracts.cs` | 旧侧配置请求/视图 DTO（枚举以字符串表达，不引用 Host 类型） |
| `src/Application/Interface/IOdmNxCatalogConfigPort.cs` | 配置目录端口：ParamDefinition / TestItem / Standard / StandardFamily / Buyer（含列表查询） |
| `src/Application/Interface/IOdmNxRuleConfigPort.cs` | 规则配置端口：Authoring 预览/草稿/发布/激活/归档/发布列表 |
| `src/Application/Interface/IOdmNxPolicyConfigPort.cs` | 绑定与策略端口：TestItemStandardBinding / RequirementPolicy / ApplicabilityPolicy |
| `src/Application/Interface/IOdmNxEvaluationRunPort.cs` | 运行记录端口：摘要列表、单条记录、结果信封、确定性回放、当前配置重评估 |
| `src/Application/Interface/IOdmNxDemoSeedService.cs` | Cycle 0 Pilling 演示 Seed 端口（幂等创建主数据与规则） |
| `src/Application/Interface/IOdmNxConfigurationQueryPort.cs` | 配置检查端口：引用反查 |
| `src/Application/Interface/IOdmNxShadowComparisonPort.cs` | P8-11 中性影子对比端口 |

### 2.2 Host 适配器

| 文件 | 说明 |
|---|---|
| `src/Application/Service/OdmNxShell/Configuration/OdmNxCatalogConfigAdapter.cs` | 调用 `IParamDefinitionService / ITestItemService / IStandardService / IStandardFamilyService / IBuyerService` |
| `src/Application/Service/OdmNxShell/Configuration/OdmNxRuleConfigAdapter.cs` | 调用 `IRuleAuthoringApplicationService / IRuleSetPublicationService` |
| `src/Application/Service/OdmNxShell/Configuration/OdmNxPolicyConfigAdapter.cs` | 调用 `ITestItemStandardBindingService / IRequirementPolicyService / IApplicabilityPolicyService` |
| `src/Application/Service/OdmNxShell/Runs/OdmNxEvaluationRunAdapter.cs` | 调用 `IEvaluationRunService` / 回放与重评估能力，输出 Exchange JSON |
| `src/Application/Service/OdmNxShell/Demo/OdmNxDemoSeedService.cs` | 通过 Catalog/Rule 端口幂等创建 Pilling 演示数据，并返回建议 Exchange 请求 JSON |
| `src/Application/Service/OdmNxShell/Configuration/OdmNxConfigurationQueryAdapter.cs` | 调用 Host `IConfigurationReferenceQueryService` 做引用反查 |
| `src/Application/Service/OdmNxShell/Shadow/OdmNxShadowComparisonAdapter.cs` | 解析 Exchange 成功响应 JSON 并调用 Host `IShadowComparisonService` |
| `src/Application/Service/OdmNxShell/OdmNxShellServiceCollectionExtensions.cs` | 注册配置、运行、检查、影子对比与演示 Seed 端口 |

依赖只在 Adapter 内出现 `OdmNx.Host.*`；旧侧接口/DTO、旧业务与前端 Controller 不引用 Host 类型。

### 2.3 HTTP API

| Controller | 路由 | 说明 |
|---|---|---|
| `OdmNxConfigurationController` | `api/odm-nx/config` | 参数定义、测试项、标准/标准族、买家套餐、规则 Preview/草稿/发布/激活/归档及列表 |
| `OdmNxPolicyConfigurationController` | `api/odm-nx/config` | 绑定、需求策略、适用性策略的列表/创建/更新/状态 |
| `OdmNxEvaluationController` | `api/odm-nx` | `evaluation/run`、`evaluation/batch`、`evaluation/plan`（plan-only）、`input-contract`；使用 Host Exchange/InputContract JSON 编解码器 |
| `OdmNxRunController` | `api/odm-nx/runs` | 运行摘要列表、单条记录、结果信封、`replay`、`reevaluate` |
| `OdmNxMigrationController` | `api/odm-nx/migration` | 旧主数据 dry-run/apply |
| `OdmNxDemoController` | `api/odm-nx/demo` | `POST seed`：幂等创建 Pilling 演示配置 |
| `OdmNxInspectionController` | `api/odm-nx/config` | `GET references`：参数/配置/发布引用反查；`GET export`：全量配置导出 JSON；`GET param-definitions/usage`：参数目录用途角色视图（输入字段/产出/需求/策略产出） |
| `OdmNxLegacyEvaluationController` | `api/odm-nx/legacy-evaluation` | `GET mode`：旧业务路由模式；`POST checklists/{id}/host`：用真实旧的 CheckList/ConditionPool 调 Host 端口验证 |
| `OdmNxShadowController` | `api/odm-nx/shadow` | `POST compare`：P8-11 中性影子对比 |

所有配置 API 返回旧侧 `Result<T>`（`IsSuccess / Value / Error / ErrorCode / ErrorDetails`）。

## 3. 当前支持的操作

### 3.1 Catalog 配置

- ParamDefinition：创建、更新、启用、废弃、查询、列表；参数用途角色视图（`GET param-definitions/usage?keyword=&status=&role=`）
- TestItem：创建、更新、状态变更、添加/更新需求组、设置参数需求、查询、列表
- StandardFamily：创建、更新、状态变更、设置贡献、查询、列表
- Standard：创建、更新、状态变更、设置贡献、查询、列表
- Buyer：创建、更新、状态变更、添加/更新套餐、添加/更新套餐行、添加/更新 manual 策略、查询、列表
- ProcedureProfile：创建、更新、状态变更、设置贡献、查询、列表
- 移除端点：需求组/需求项、标准/标准族/ProcedureProfile 贡献、买家套餐/套餐行/manual 策略、绑定额外需求

所有调用均经过 Host Application 的领域校验、ID 规范化和状态/引用检查。

### 3.2 Rule 配置

- 规则 Preview（DSL / CanonicalJson / StructuredDtoJson）
- 创建规则发布草稿
- 更新草稿源并重新编译
- 查询草稿可编辑源
- 发布草稿、启用发布、归档发布
- 查询单个发布元数据与按作用域/状态列表

`AuthoringSourceFormat.LegacyImported` 在 Adapter 入口直接拒绝；仅接受 Host 原生规则源。

### 3.3 绑定与策略配置

- TestItemStandardBinding：按 TestItem 列表、按 Id 查询、创建、更新、状态变更、设置/移除额外参数需求
- RequirementPolicy：按作用域列表、查询、创建、更新、状态变更
- ApplicabilityPolicy：按作用域列表、查询、创建、更新、状态变更

### 3.4 运行期 Exchange 测试入口

- `POST /api/odm-nx/evaluation/run`：接收 Exchange v1 请求 JSON，调用 `IEvaluationRunService` 并返回 Exchange v1 响应信封；
- `POST /api/odm-nx/evaluation/batch`：接收批量协议 v1 JSON，调用 `IEvaluationBatchService`；
- `POST /api/odm-nx/evaluation/plan`：模拟编排（plan-only），调用 `IEvaluationOrchestrator.PreviewPlanAsync`，只解析套餐/适用性/控制层与完整求值计划，不执行普通规则层、不写运行记录；
- `POST /api/odm-nx/input-contract`：接收 Input Contract 请求 JSON，返回需要的外部 Condition Context 字段。

这些入口用于在配置完成后，用旧架构/外部提供的条件数据跑真实用例验证。

### 3.5 运行记录与回放

- `GET /api/odm-nx/runs`：按测试项/状态/时间范围查询运行摘要（分页参数由 Host 查询契约控制）；
- `GET /api/odm-nx/runs/{runId}`：查询单条运行元数据与输入摘要；
- `GET /api/odm-nx/runs/{runId}/result`：返回持久化的 Exchange v1 响应 JSON 信封；
- `POST /api/odm-nx/runs/{runId}/replay`：使用持久化快照与输入做确定性回放；
- `POST /api/odm-nx/runs/{runId}/reevaluate`：使用当前已激活配置对原输入重评估，结果作为新运行记录。

### 3.6 Demo Seed（Cycle 0）

- `POST /api/odm-nx/demo/seed`：可重复调用；创建/补齐以下演示配置：
  - ParamDefinition：`PillingCycle`、`Mode`、`BuyerCode`、`FiberContent`；
  - TestItem：`PFO_008`（Pilling Resistance）及 `Base` 需求组/参数需求；
  - StandardFamily：`ISO-12945` 与标准 `ISO-12945-1`（默认贡献 `PillingCycle`）；
  - Buyer：`SFL_NGB_10001`，套餐 `PKG-WOVEN` / `PKG-KNIT` 及对应套餐行；
  - 规则发布：`StandardFamily:ISO-12945@1.0.0`，DSL 草稿 → 发布 → 激活（与 `tests/fixtures/standard-logic/pilling-cycle-sfl-ngb-10001-category.v1.dsl` 一致）；
  - 绑定：`PFO_008` × `ISO-12945-1`（Active，无 supplement，不改变主演示计划）；
  - 策略脚手架：`RequirementPolicy:PFO_008-control` 与 `ApplicabilityPolicy:PFO_008-demo-noop`（均 Draft、不参与主演示求值）；
  - 返回建议的 Exchange v1 请求 JSON（`DEMO-PFO-008-WOVEN`），可直接提交 `evaluation/run` 验证 `PillingCycle = 2000`；
  - 一键脚本：`Scripts/odm-nx-demo-seed.ps1`（Seed → run → replay → 可选引用反查），详见 `docs/27-cycle0-demo-walkthrough.md`。

### 3.7 查询、候选与引用反查

- 分页搜索（`GET .../search?keyword=&status=&page=&pageSize=`）：
  - `param-definitions/search`、`test-items/search`、`standard-families/search`、`standards/search`、`buyers/search`、`procedure-profiles/search`；
  - `rule-sets/search` 额外支持 `scopeType` / `scopeKey`；
  - `pageSize` 取值 1–200，响应为 `OdmNxPagedResult<T>`（`Items / Page / PageSize / TotalCount / TotalPages`）；
  - 关键字匹配标识、名称、描述等字段（忽略大小写），状态按枚举字符串精确过滤。
- 下拉候选（仅返回 Active 主数据）：
  - `candidates/param-definitions`、`candidates/test-items`、`candidates/standard-families`、`candidates/standards`、`candidates/buyers`、`candidates/procedure-profiles`（支持 `keyword`）；
  - `candidates/rule-sets`：仅返回 Published / Active 发布，可按 `scopeType` / `scopeKey` / `keyword` 过滤。
- 引用反查：
  - `GET /api/odm-nx/config/references?resourceType=...&key=...`
  - 支持 `Parameter / TestItem / Standard / StandardFamily / ProcedureProfile / Buyer / RuleSetPublication / RuleSetReference`；
  - 扫描需求、贡献、绑定、买家套餐行/ManualPolicy、策略作用域/目标、发布快照动作目标与条件字段；
  - 返回结构化 `SourceType / SourceKey / Field / Detail`，供停用/归档前影响评估。

### 3.8 统一条件编译入口

- `POST /api/odm-nx/config/conditions/compile`
- 请求：`{ "format": "Dsl | CanonicalJson | StructuredDtoJson", "sourceText": "..." }`
- 响应：`OdmNxConditionCompileView`（`IsValid / ConditionJson / Description / Diagnostics`）；
- DSL 支持 `and/or/not`、比较、`in`、`exists/isMissing/isNull/isEmpty`、`any/all/between/let` 及值表达式；
- 产出的 `ConditionJson` 可直接用于需求组 `ActivationConditionJson` 与适用性策略 `ConditionJson`。

### 3.9 全量配置导出

- `GET /api/odm-nx/config/export`
- 返回 `Result<OdmNxConfigurationExportView>`：`exportJson` 为可读中性 JSON 字符串（含主数据、ProcedureProfile、绑定、策略、规则发布快照与 Authoring 源文档）；
- 用于 Cycle 1 迁移/备份与 ODM 初始化核对，详见 `docs/28-port-and-data-mapping-template.md`。

### 3.10 旧业务真实接线（路由 + 只读验证）

- `CheckListAppService.CalculateParamAsync` 已改为通过 `IOdmNxCheckListEvaluationRouter` 调用参数生成；
- 路由由 `OdmNx:Evaluation:Mode` 控制：`Legacy`（默认）/ `Host` / `Shadow`（双跑比较日志，业务结果仍返回旧引擎）；
- `OdmNxLegacyEvaluationController` 提供只读验证入口：`GET /api/odm-nx/legacy-evaluation/mode`、`POST /api/odm-nx/legacy-evaluation/checklists/{checkListId}/host`；
- 详见 `docs/27-cycle0-demo-walkthrough.md`。

### 3.11 P8-11 中性影子对比

- `POST /api/odm-nx/shadow/compare`
- 请求：`{ "scenarioId", "legacyParameters": {...}, "newResultJson": "<Exchange 成功响应 JSON>", "legacySourceHints"?, "categoryOverrides"?, "numericTolerance"? }`
- 输出参数差异、选中来源差异与分类（`LegacyBug / NewBug / SemanticsToConfirm / ExpectedDesignDifference`）；
- 详见 `docs/25-p8-11-shadow-comparison.md`。

## 4. 错误映射

Host `Result<T>` 失败时，Adapter 映射为旧侧 `Result<T>`：

- `Error = hostError.Message`
- `ErrorCode = hostError.Code`（沿用 `HOST_INVALID_REQUEST / HOST_NOT_FOUND / HOST_DOMAIN_RULE_VIOLATION / HOST_ALREADY_EXISTS` 等稳定码）
- `ErrorDetails = hostError.Details`

枚举/格式解析失败返回 `HOST_INVALID_REQUEST`。

## 5. 当前边界与后续

### 已满足

- 旧 Web 配置链路可以在不引用 Host Domain/Infrastructure 的前提下调用 Host 配置能力；
- 前端配置页面所需的核心列表与写入端点已具备；
- 新规则配置完全采用 Host 原生规则源，不依赖旧 ConditionPattern；
- 配置写入独立 `OdmNxHost` 新库；
- Exchange 请求/批量/输入契约 JSON 已有 HTTP 入口，可用于实际用例测试；
- 旧架构与旧数据库保持不变，可并行运行。

### 后续可补足

- 前端配置 UI 与实际页面联调；
- 旧业务 `CheckListAppService` 等真正切到 `IOdmNxEvaluationPort`，并由旧业务组装 `LegacyParameters` 调用影子对比；
- 配置一致性校验与 plan-only 预演（贡献↔规则实际产出一致性、字段路径 Warning）；
- 配置全量导出、发布版本 diff 等 Cycle 1 工具。

## 6. 验证

- 旧 Web 宿主构建：0 错误（含运行记录/回放/重评估、移除端点、Demo Seed、配置导出、旧业务路由器与检测单验证入口后）；
- Host 测试：**119** 个通过（Domain 24 / Authoring 9 / Application 15 / Infrastructure 71）。

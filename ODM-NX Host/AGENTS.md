# ODM-NX Host AGENTS

## 目录定位

本目录承载 ODM-NX 的外层宿主领域模型、应用用例、宿主侧基础设施与新旧桥接。
`Odm-NX Core`（位于 `../Odm-NX core/`）是纯计算内核，本目录不得把宿主概念反向带入 Core。

## 已确认决策

1. **模块化单体 + 绞杀者迁移**：独立 solution/类库，由现有 Web 宿主作为组合根逐步引用；不新建独立 Web 服务，不塞进旧 `src/`。
2. **并行模型**：新模型与旧宿主模型并行，逐步切换；不静默删改旧代码。
3. **独立新数据库**：新宿主与 Core 运行使用新数据库；聚合根设计完成后再建表。
4. **先聚合后 SQL**：新增/修改聚合字段时，先评审领域模型，再更新 SQL 与 Infrastructure 映射。
5. **复杂买家 + 影子验证**：现有线上简单买家保留；新架构支持更复杂买家，旧买家作为影子/双跑对照基准。

## 依赖红线

- `OdmNx.Host.Domain`：仅 BCL；不得引用 EF、ASP.NET、Microsoft.Extensions.Logging、旧宿主 `NX_lims_Softlines_Command_System` 类型或 `OdmNx.ParamEngine.Core/Application` 实现细节（领域模型保持独立）。
- `OdmNx.Host.Application`：只依赖 `Domain` 与 `ODM-NX Core` 的 Application/Core；不直接访问 DbContext。
- `OdmNx.Host.Infrastructure`：实现 Application 端口，可使用 EF Core 与独立数据库；不得让持久化实体泄露到 Domain/Application。
- `OdmNx.Host.Integration`：只在此层做旧宿主聚合 ↔ 新模型转换；**禁止引用现有 Web 宿主工程**（会造成循环引用），旧类型通过宿主组合根或后续抽取的 legacy contracts 项目桥接。
- 现有 Web 宿主（根目录 csproj）作为组合根引用本模块；新模块不得反向依赖旧 `src/` 中的业务实现。

## 文档同步

- 设计依据：`../Odm-NX core/docs/06-outer-domain-model.md`（第一章思考指引、第二章候选设计思路）。
- 需变更计算语义/交换协议时，先更新 `Odm-NX core/docs/02` 或 `docs/04` 与契约 Schema。
- 新增表或字段前先更新 SQL 与数据库文档，再同步 Infrastructure 映射。

## 构建验证

修改后至少运行：

```bash
dotnet build "OdmNx.Host.sln"
dotnet test "OdmNx.Host.sln"
```

## 当前阶段

已完成 Phase 1：通用领域基类、Application 通用契约与 Infrastructure 通用封装。
已完成 Phase 2：`ParamDefinition` 参数目录聚合（Domain / Application 用例 / EF 映射 / 迁移 `InitialHostSchema` / `database/schema-v1.sql` / `docs/01-param-definition.md`）。
已完成 Phase 3：`TestItem` + owned `RequirementGroup` + `TestItemParameterRequirement` 需求契约聚合（Domain / Application 用例 / EF 映射 / 迁移 `InitialHostSchema` / SQL / `docs/02-test-item-requirements.md`）。
已完成 Phase 4：`Standard` / `StandardFamily` / `ProcedureProfile` + `StandardParameterContribution`（Role/Capabilities/贡献声明/仓储/EF 迁移 `AddParameterScopes`/SQL/`docs/03-parameter-scopes.md`）。
已完成 Phase 5：`Buyer` + `BuyerPackage` + `PackageItemLine` + `BuyerManualPolicy`（套餐选择策略默认 ConflictError、目标引用/参数校验、EF 迁移 `AddBuyersAndPackages`/SQL/`docs/04-buyers-and-packages.md`）。
已完成 Phase 6：`RuleSetPublication` / `TestItemStandardBinding` / `RequirementPolicy` / `ApplicabilityPolicy` 与 `ScopedRuleSetProvider`（Core 规则集/条件静态校验、发布启用归档旧 Active、绑定额外需求、EF 迁移 `AddPublicationsAndPolicies`/SQL/`docs/05-publications-and-policies.md`）；当前三个测试工程共 44 个测试通过。
已完成 Phase 7：中性运行时编排（`EvaluationRequest` / `EvaluationRunResult`、`PackageSelectionResolver`、`ApplicabilityResolver`、`EvaluationPlanResolver`、`EvaluationOrchestrator`，见 `docs/06-runtime-orchestration.md`、`docs/07-runtime-orchestration-implementation.md`）；`CheckListItem` 等外部业务上下文仍只在 `OdmNx.Host.Integration` 翻译，不进入 Host Domain/Application；当前三个测试工程共 50 个测试通过。
下一步：Phase 8 已拆分为候选清单 `docs/08-phase8-candidate-backlog.md`，逐项确认是否实现及协议细节；历史“不实现旧宿主适配”边界已由 `docs/19` 的旧 Web 宿主最小接入更新。P8-01/P8-02/P8-04 已确认并实现（`docs/09`、`docs/10`、`docs/14`），P8-03 已实现（`docs/15`），P8-05 已实现（`docs/16`），P8-06 已实现（`docs/17`），P8-07 已实现（`docs/18`），P8-08 已实现（`docs/21`），P8-12 已实现（`docs/22`），P8-10 旧主数据导入基础版已实现（`docs/23`，含旧 Web `OdmNxShell/Migration` 与 Host 中性 `IConfigurationImportService`；P8-09 旧规则转换不实施）；旧 Web 宿主最小接入已实现（`docs/19`）；计算输入契约已实现（`docs/20`）；旧 Web Host 原生配置 Shell（Catalog/Rule/Policy 端口与 Adapter、配置 Controller、Exchange/InputContract Controller、列表/分页搜索/下拉候选/引用反查/条件编译、运行记录/回放/重评估、Demo Seed、移除端点、全量配置导出，见 `docs/24`）；P8-11 中性影子对比最小实现已落地（`docs/25`）；旧业务 `CheckListAppService.CalculateParamAsync` 已通过 `IOdmNxCheckListEvaluationRouter`（Legacy/Host/Shadow）接入 `IOdmNxEvaluationPort`，并提供 `legacy-evaluation` 只读验证入口；前端指南与演示/映射文档见 `docs/26`、`docs/27`、`docs/28`。**新规则编写/注入器 A1 ~ A7 已实现（`OdmNx.Host.Authoring` + `RuleAuthoringApplicationService` + 源文档持久化；见 `docs/11-rule-authoring-injection.md`），并已用 `tests/fixtures/standard-logic/` 中 AATCC TM8 / ISO 105-X12 / ISO 6330 / AATCC TM135 转换夹具完成全链路验证；当前共 119 个测试通过（含 Authoring 期严格目标参数语义校验、Pilling 实际案例走查 `docs/12-pilling-cycle-case-walkthrough.md`、按纤维库 Category 属性表达多数类别的类别版 DSL，以及能力槽位提供者选择 P8-04、参数来源/Sealed P8-03、条件回流可见性 P8-05、中性运行记录持久化与回放 P8-06、Host 外部交换协议 v1 P8-07、批量求值协议 P8-08、N/A 输出统一与覆盖授权 P8-12、旧库主数据导入基础版 P8-10（P8-09 不实施）、旧 Web 宿主架构守卫与计算输入契约）。** 另新增前端配置对接讨论稿 `docs/13-frontend-integration-discussion.md`（配置难度评估、前端对接约定建议、后端缺口与推进顺序；仅讨论，未实现）。开发周期与 ODM 拆解复现计划见 `docs/development-cycle-and-odm-decomposition-plan.md`（ODM 不接受 DLL/文件夹注入约束下的折中路线、Cycle 0–3 目标与全部拆分的准备清单；计划说明，不改变代码与契约）。参数定义角色可见性优化建议见 `docs/29-parameter-role-visibility-optimization.md`（区分输入字段/产出参数/需求项/策略产出/Host 注入的多角色只读视图；仅建议，未改代码）。Pilling Demo 规则作用域拆分的前端变更通知见 `docs/30-frontend-change-notice-pilling-demo-rule-scope.md`（后端 Demo Seed 已按通知实现：标准族通用规则 + 买家覆盖规则 + BuyerManualPolicy；已有旧数据自动升版并更新标准族 RuleSetRef）。后端改进（2026-12-27）：Demo Seed 拆分、参数目录用途只读服务 `IParameterCatalogUsageService` + `GET /api/odm-nx/config/param-definitions/usage`、策略作用域校验（RequirementPolicy 仅 Global/TestItem/Buyer，ApplicabilityPolicy 拒绝 ProcedureProfile）；当前共 120 个测试通过。2026-12-28 运行时输入契约：新增 `IRuntimeInputContractService` / `RuntimeInputContractService`、`RuntimeInputContractJson`、`POST /api/odm-nx/input-contract/runtime`、Schema `contracts/host-runtime-input-contract.v1.schema.json` 与 `docs/31`、前端通知 `docs/32`；`RuntimeConditionContextBuilder` 在 `BuyerId` 非空且未显式传 `BuyerCode` 时自动注入 `BuyerCode`；`RuntimeInputContractTests` 6 项覆盖自动套餐/控制层/需求组/冲突选择/降级路径；当前共 126 个测试通过。2026-12-27 Scope 模型清理：移除 Standard/StandardFamily/ProcedureProfile 的 Role 及 ScopeRole 枚举；Standard 增加 StandardCode（与 StandardId 分离）；新增迁移 UpdateScopeRoleAndStandardCode 与 database/migration-scope-role-and-standard-code.sql（先清数据再变更表结构，待执行）。

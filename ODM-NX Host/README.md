# ODM-NX Host

> 独立接入任意 .NET 8+ 项目的边界、前提与接入路径见 `docs/host-integration-guide.md`。

ODM-NX 外层宿主领域模型的独立工作区模板。由内到外参考 `ODO-NX Core`（实际路径 `Odm-NX core/`）的纯净计算内核，重新设计 NX-lims 的参数配置、需求契约、规则发布与求值编排。

## 已确认的建设决策

1. **模块化单体 + 绞杀者迁移**：新宿主模型以独立解决方案/类库承载，由现有 Web 宿主作为组合根逐步引用；不新建独立 Web 服务，也不继续塞进旧 `src/`。
2. **并行模型**：新模型与旧 `TestItem / Standard / Buyer / ParamStructure / ParamRule` 并行存在，逐步切换。
3. **独立新数据库**：新宿主与 ODM-NX Core 运行使用新数据库，不与旧宿主库混用；聚合根设计完成后再通过 SQL 建表。
4. **先聚合后建表**：先完成宿主聚合根与领域模型设计并评审通过，再更新 SQL schema 与 Infrastructure 映射。
5. **复杂买家与影子验证**：现有线上简单买家的逻辑保留；新架构用于实现更复杂买家，并将旧买家作为影子验证（Shadow / Dual-run）对照对象。

## 目录结构

```text
ODM-NX Host/
├─ OdmNx.Host.sln
├─ README.md
├─ AGENTS.md
├─ src/
│  ├─ OdmNx.Host.Domain/          # 宿主领域模型（聚合、值对象、枚举、领域服务）
│  │  ├─ Aggregates/
│  │  ├─ ValueObjects/
│  │  ├─ Enums/
│  │  └─ Services/
│  ├─ OdmNx.Host.Application/     # 应用服务、契约、端口、校验、编排
│  │  ├─ Contracts/
│  │  ├─ Interfaces/
│  │  ├─ Services/
│  │  ├─ Validation/
│  │  └─ Orchestration/
│  ├─ OdmNx.Host.Infrastructure/  # 新库 EF 映射、仓储、规则集快照 provider
│  │  ├─ Persistence/
│  │  ├─ Repositories/
│  │  └─ Providers/
│  └─ OdmNx.Host.Integration/     # 新旧宿主桥接（legacy 类型只在此层转换）
│     └─ Legacy/
└─ tests/
   ├─ OdmNx.Host.Domain.Tests/
   └─ OdmNx.Host.Application.Tests/
```

## 依赖方向

```text
OdmNx.Host.Domain        （纯领域，无宿主/EF/ASP.NET 依赖）
       ▲
OdmNx.Host.Application   → Domain + ODM-NX Core Application/Core
       ▲
OdmNx.Host.Infrastructure → Domain + Application（EF Core、新数据库）
OdmNx.Host.Integration   → Domain + Application（桥接旧宿主；不引用旧 Web 工程以避免循环依赖）
```

现有 Web 宿主（根目录 `NX-lims Softlines Command System.csproj`）作为组合根，后续按需引用本模块项目并注册服务。

## 当前阶段

已完成 **Phase 1：通用领域基类 + Infrastructure 通用封装**：

- Domain：`Entity<TId>`、`AggregateRoot<TId>`、`ValueObject`、`IDomainEvent`、`IAuditableEntity`、`IConcurrencyEntity`、`AuditableAggregateRoot<TId>`、`DomainException`
- Application：`Result` / `Result<T>`、`ApplicationError` / `HostErrorCodes`、`IClock`、`IUnitOfWork`、`IRepository<TEntity,TId>`
- Infrastructure：`HostDbContext`（默认 schema `odm_nx_host`、审计自动填充）、`HostUnitOfWork`、`EfRepositoryBase<TEntity,TId>`、UTC DateTime 转换器、JSON 值转换器/比较器、`HostModelBuilderExtensions`、设计时工厂、`AddHostInfrastructure(connectionString)` DI 扩展
- Tests：Domain / Application / Infrastructure 三个测试工程覆盖基类、结果模型、转换器、审计、仓储基类、依赖方向
- 约定：新库连接串由组合根传入 `AddHostInfrastructure(connectionString)`；设计时迁移连接串环境变量 `ODM_NX_HOST_CONNECTION`（缺省本机 LocalDB `OdmNxHost`）

### Phase 2 已完成（2026-12-24）

- 聚合：`ParamDefinition`（`ParamDefinitionId`、`ParamValueType`、`ParamDefinitionStatus`、允许值/精度/状态不变式与生命周期方法）
- 应用层：`ParamDefinitionService`（Create/Update/Activate/Deprecate/Get）、`IParamDefinitionRepository`、DTO/Command、`AddHostApplicationServices()`
- 基础设施：`ParamDefinitionConfiguration`、`ParamDefinitionRepository`、`AddHostInfrastructure` 注册仓储、EF Core 迁移 `InitialHostSchema`
- 数据库：`database/schema-v1.sql`（schema `odm_nx_host` + `param_definitions`）
- 文档：`docs/01-param-definition.md`
- 测试：Domain 10 / Application 6 / Infrastructure 6，共 22 个测试通过

### Phase 3 已完成（2026-12-24）

- 聚合：`TestItem` + owned `RequirementGroup` + `TestItemParameterRequirement`（`TestItemId`、`TestGroup`、`TestItemStatus`、`RequirementGroupRole`、`RequirementMissingPolicy`）
- 应用层：`TestItemService`（创建/更新/状态/需求组/需求项/查询，校验引用参数存在且 Active）、`ITestItemRepository`、DTO/Command
- 基础设施：`TestItemConfiguration`（owned 表 + 唯一索引）、`TestItemRepository`、迁移 `InitialHostSchema`
- 数据库：`database/schema-v1.sql` 追加 `test_items / test_item_requirement_groups / test_item_parameter_requirements`
- 文档：`docs/02-test-item-requirements.md`
- 测试：Domain 14 / Application 7 / Infrastructure 7，共 28 个测试通过
- 另：修复旧 Web 宿主 `NX-lims Softlines Command System.csproj` 未排除 `ODM-NX Host/**` 导致的程序集特性重复问题（已追加 DefaultItemExcludes 与 Compile/Content 排除，HTTP 启动实测 200）

### Phase 4 已完成（2026-12-24）

- 聚合：`Standard`、`StandardFamily`、`ProcedureProfile` + owned `StandardParameterContribution`
- 模型：`StandardId / StandardFamilyId / ProcedureProfileId`、`ScopeRole`、`ScopeStatus`、能力集合、参数贡献（默认生产者/优先级/依赖输入）
- 应用层：`StandardService` / `StandardFamilyService` / `ProcedureProfileService`（创建/更新/状态/查询/贡献声明，校验参数定义 Active 与标准族存在）
- 基础设施：三套 EF 配置 + 贡献 owned 表、仓储与 DI 注册、迁移 `AddParameterScopes`
- 数据库：`database/schema-v1.sql` 追加 6 张表（standards / standard_families / procedure_profiles 及各自贡献表）
- 文档：`docs/03-parameter-scopes.md`
- 测试：Domain 16 / Application 8 / Infrastructure 8，共 32 个测试通过

### Phase 5 已完成（2026-12-24）

- 聚合：`Buyer` + owned `BuyerPackage` + `PackageItemLine` + `BuyerManualPolicy`
- 模型：`BuyerId / BuyerPackageId / BuyerPackageLineId`、`PackageSelectionPolicyMode`、`BuyerManualPolicyType`
- 应用层：`BuyerService`（买家/套餐/套餐行/策略 CRUD，校验目标引用与参数 Active）、`IBuyerRepository`、DTO/Command
- 基础设施：`BuyerConfiguration`（4 张 owned 表 + 唯一索引）、`BuyerRepository`、迁移 `AddBuyersAndPackages`
- 数据库：`database/schema-v1.sql` 追加 `buyers / buyer_packages / buyer_package_lines / buyer_manual_policies`
- 文档：`docs/04-buyers-and-packages.md`
- 测试：Domain 18 / Application 9 / Infrastructure 9，共 36 个测试通过

### Phase 6 已完成（2026-12-24）

- 聚合：`RuleSetPublication`、`TestItemStandardBinding` + owned 额外需求、`RequirementPolicy`、`ApplicabilityPolicy`
- 模型：`RuleSetScopeType / RuleSetPublicationStatus / ApplicabilityTargetType / ApplicabilityOutcome`、Reference/内容 SHA-256 哈希、发布生命周期（Draft → Published → Active → Archived）
- 应用层：`CoreRuleSetJson`（Core `RuleSetSnapshot`/`ConditionNode` 反序列化与 `RuleSetValidator` 静态校验）、`RuleSetPublicationService`（启用时归档旧 Active）、`TestItemStandardBindingService`、`RequirementPolicyService`、`ApplicabilityPolicyService`
- 基础设施：4 套 EF 配置 + 额外需求 owned 表、4 个仓储、`ScopedRuleSetProvider : IParamRuleSetProvider`（Reference/Global Active 解析、状态过滤）、DI 注册、迁移 `AddPublicationsAndPolicies`
- 数据库：`database/schema-v1.sql` 追加 `rule_set_publications / test_item_standard_bindings / test_item_standard_binding_requirements / requirement_policies / applicability_policies`
- 文档：`docs/05-publications-and-policies.md`
- 测试：Domain 21 / Application 12 / Infrastructure 11，共 44 个测试通过

### Phase 7 已完成（2026-12-24）

- 中性运行时契约：`EvaluationRequest` / `EvaluationRunResult` / `EvaluationPlanSnapshot` / `ApplicabilityDecision` / `PackageSelectionDecision` / `ParameterResolution` / `LayerExecutionTrace` / 诊断稳定码；不包含 `CheckListItem` 等外部业务单据
- 编排流水线：`PackageSelectionResolver`（ConflictError / ExplicitPick / Priority / EquivalentDedupe，不静默取首个）→ `ApplicabilityResolver`（Active 策略 + 结构化 `Manual` 套餐条件上下文 + 授权强制适用覆盖链）→ `EvaluationPlanResolver`（控制层、需求展开、标准/标准族贡献依赖 DAG 拓扑）→ `EvaluationOrchestrator`（分层调用 Core 并汇总参数来源/Trace）
- 运行时约定：仅 Active 适用性策略/需求策略/绑定/套餐参与；需求组/参数级 N/A 支持；参数级 N/A 写入 `"N/A"`；缺失输入提供者返回 `HOST_MISSING_PRODUCER`
- 仓储扩展：绑定按 TestItem 列表查询、需求策略/适用性策略按作用域查询
- DI：注册 `IConditionEvaluator`、`IParamEngineRuntime`、解析器与编排器
- 文档：`docs/06-runtime-orchestration.md`（边界）、`docs/07-runtime-orchestration-implementation.md`（实现）
- 测试：Domain 21 / Application 12 / Infrastructure 17，共 50 个测试通过
- 暂缓：可选中性运行记录持久化（`evaluation_runs`）、`ProcedureProfile` 能力提供者完整选择、旧宿主 `CheckListItem → EvaluationRequest` 适配（Phase 8）

### Phase 8 拆分（待逐项确认，尚未实现）

- 候选清单见 `docs/08-phase8-candidate-backlog.md`（P8-01 ~ P8-12，覆盖运行时校验/补偿、来源优先级/Sealed、能力提供者、运行记录与 JSON 协议、批量协议、旧规则/数据迁移、影子对比框架、N/A 授权协议）。
- 已确认：本轮 Phase 8 **不实现**旧宿主 `CheckListItem / ConditionPool → EvaluationRequest` 适配；所有条目待逐项确认后再实施。
- **P8-01 已确认并实现（2026-12-24）**：需求满足性校验、`UseDefault` 正常/兜底区分、`UseSupplementRule` 严格来源与冲突标记、`EvaluationRunResult.Validation` 结构化验收结果；详见 `docs/09-p8-01-requirement-validation.md`。
- **P8-02 已确认并实现（2026-12-24）**：最终生成参数按 `ParamDefinition` 校验（类型安全转换/允许值/精度/定义缺失或未激活），`Validation.ParameterValidations` 输出全部记录转人工 check；详见 `docs/10-p8-02-parameter-validation.md`。当前三个测试工程共 53 个测试通过（Domain 21 / Application 12 / Infrastructure 20）。
- **暂缓**：P8-03 暂缓，先进行使用需求在当前架构下的覆盖率核对。
- **优先级调整（2026-12-24）**：新增独立纯类库 `OdmNx.Host.Authoring`（规范 JSON / 结构化 DTO / 人类友好 DSL / 编译期模板宏 / 可编辑源 / 预览），优先级提前到 P8-03 之前；设计、调用链路与测试例见 `docs/11-rule-authoring-injection.md`。旧 `ConditionPattern` 不再是新规则主链路前置；P8-09 旧规则转换已确认不实施，P8-10 仅保留旧主数据导入。
- **A1 ~ A7 已实现（2026-12-24）**：`OdmNx.Host.Authoring` 三种编译入口 + 预览、DSL 解析/模板展开、Host `RuleAuthoringApplicationService`、`RuleSetAuthoringDocument` 持久化（迁移 `AddRuleSetAuthoringDocuments`）均已完成；当前共 **60** 个测试通过（Domain 21 / Authoring 4 / Application 12 / Infrastructure 23）。
- **标准逻辑夹具验证（2026-12-24）**：从 `tests/标准逻辑解读-v1.xlsx` 抽取 AATCC TM8、ISO 105-X12、ISO 6330、AATCC TM135 代表性逻辑转换为 JSON 夹具（`tests/fixtures/standard-logic/`），通过 Authoring → Publication → Host Orchestrator → Core 全链路测试验证。
- **实际 Pilling 案例验证（2026-12-24）**：`pilling-cycle-sfl-ngb-10001.v1.dsl` 覆盖 BuyerCode gate、Woven Package 2000、Knit 纤维二级表达式（Animal 7200 / Plant 14400 / Synthetic+ManMade 10800）；并补充 `pilling-cycle-sfl-ngb-10001-category.v1.dsl` 版本，用纤维库属性 `Category` + 类别合计最大者直接表达 manual 语义，不枚举纤维名称；Mode 默认值由 TestItem 需求 `UseDefault` 提供，PillingCycle 以数值 + `ParamDefinition.Unit = revs` 表达；走查见 `docs/12-pilling-cycle-case-walkthrough.md`。当前共 64 个测试通过（Domain 21 / Authoring 6 / Application 12 / Infrastructure 25）。
- **前端配置对接讨论稿（2026-12-25）**：新增 `docs/13-frontend-integration-discussion.md`，记录配置难度评估、三种规则编写入口定位、前端对接约定建议（通用错误码、查询缺口、条件语言统一、规则工作台闭环、配置自检/plan-only、对外协议待确认项）与建议推进顺序；仅讨论，不改变现有契约与代码。
- **P8-04 已确认并实现（2026-12-25）**：能力槽位与提供者选择（`RequirementGroup.RequiredCapabilities` + `Standard/StandardFamily/ProcedureProfile.ProvidedCapabilities` + 套餐行/Binding/请求/买家 manual 控制输出选择链），支持 `RuleSetScopeType.ProcedureProfile`、`CapabilityProviderCatalog`、`EvaluationPlanSnapshot.CapabilityProviderDecisions`，迁移 `AddCapabilityProviderSelection`；详见 `docs/14-capability-provider-selection.md`。
- **P8-03 已实现（2026-12-25）**：贡献层/需求层 `IsSealed` + 可配置作用域 `SourcePriority` + 需求级 `SourcePrecedence` + 运行时候选裁决；支持 sealed 保护、sealed/Input 冲突与同优先级冲突人工裁定、`ParameterResolution` 候选链与 `Validation.SourceConflicts`；迁移 `AddParameterContributionSealed`、`AddRequirementSealedAndSourcePriority`；详见 `docs/15-parameter-source-resolution.md`。
- **P8-05 已实现（2026-12-25）**：参数回流条件可见性（需求/贡献 `IsEligibleAsCondition` 默认 true），运行时过滤后续规则条件上下文，隐藏参数仍保留在结果/验收/P8-02，`RequiredInput` 依赖隐藏参数计划期冲突失败；迁移 `AddConditionEligibility`；详见 `docs/16-condition-visibility-p8-05.md`。
- **P8-06 已实现（2026-12-25）**：中性 `evaluation_runs` 持久化、摘要查询、确定性回放与当前配置重评估分离、Trace 超阈值裁剪；迁移 `AddEvaluationRunStore`；详见 `docs/17-evaluation-run-persistence.md`。
- **P8-07 已实现（2026-12-25）**：Host 外部交换协议 v1（显式外部 DTO + mapper + `contracts/host-evaluation-exchange.v1.schema.json` + `contractVersion/success/data/error` 信封 + 完整结果投影）；不新增 HTTP；详见 `docs/18-host-exchange-protocol.md`。
- **旧 Web 宿主最小接入（2026-12-25）**：旧 `src` 清除 Core 直连引用与旧 Core adapter；根 Web 组合根注册 Host Application/Infrastructure + `OdmNxHost` 独立连接串；新增旧类型端口 `IOdmNxEvaluationPort` 与进程内 P8-07 transport 适配器；新增架构边界守卫测试；详见 `docs/19-legacy-web-host-integration.md`。
- **计算输入契约（2026-12-25）**：新增只读 Host Condition Context Contract（`IEvaluationInputContractService` + `EvaluationInputContractJson` + `contracts/host-evaluation-input-contract.v1.schema.json`），区分 `ExternalInput / HostInjected / PolicyDerived / LayerOutput`，支持规则集 AST 字段路径提取与未声明字段 Warning；不改变运行期 Inputs 强校验语义；详见 `docs/20-evaluation-input-contract.md`。
- **P8-08 已实现（2026-12-25）**：批量求值薄信封协议 v1（`IEvaluationBatchService` + `EvaluationBatchService` + `EvaluationBatchJson` + `contracts/host-evaluation-batch.v1.schema.json`）；每项独立复用 P8-07 单条请求/结果，按顺序执行、逐项隔离失败、默认最大 100 项、逐项独立写入 P8-06 运行记录；不共享 Inputs/套餐、不建表、不新增 HTTP；详见 `docs/21-p8-08-batch-evaluation.md`。
- **P8-12 已实现（2026-12-25）**：适用性覆盖授权端口 `IApplicabilityOverrideAuthorizer` + 审计字段（`authorizedBy / authorizationMethod / authorizedAtUtc`）、N/A 输出统一（参数/需求组写 `"N/A"`，TestItem/Standard 作用域级不合成参数）、`BuyerPackageItem` / `TestItemStandardBinding` 策略作用域与输入契约同步；exchange v1 增加可选审计字段、无库表迁移；详见 `docs/22-p8-12-na-authorization.md`。
- **P8-10 旧主数据导入基础版已实现；P8-09 不实施（2026-12-26）**：Host 新增中性 `IConfigurationImportService`（DryRun/Apply、严格 ID 规范化、重复/冲突/规则集校验、幂等跳过、报告）；旧 Web 新增 `OdmNxShell/Migration`（旧 `dbContext` 只读映射、仅迁移参数定义/测试项/标准族/标准/买家套餐主数据、dry-run/apply API）；**不转换旧 Formula/ParamRule/ConditionPattern**，新规则走 Host Authoring 原生配置链路；不建映射表、Host 不感知旧库；详见 `docs/23-p8-10-legacy-master-data-import.md`。当前共 **109** 个测试通过（Domain 24 / Authoring 6 / Application 12 / Infrastructure 67）。
- **旧 Web Host 原生配置 Shell（2026-12-26）**：新增 `IOdmNxCatalogConfigPort` / `IOdmNxRuleConfigPort` / `IOdmNxPolicyConfigPort` 及对应 Adapter；旧侧 DTO 调用 Host Application 配置/Authoring/Publication/绑定与策略服务；新增配置列表查询（含 ProcedureProfile）与移除端点、`OdmNxConfigurationController` / `OdmNxPolicyConfigurationController`、`OdmNxEvaluationController`（Exchange run/batch/input-contract）、`OdmNxRunController`（运行列表/结果/回放/重评估）以及 `OdmNxDemoController`（Cycle 0 Pilling 幂等 Seed）；仅接受 Host 原生规则源（CanonicalJson / StructuredDtoJson / Dsl），拒绝 LegacyImported；详见 `docs/24-host-configuration-shell.md`。
- **Cycle 0 旧业务接线 / Demo Seed 扩展 / 配置导出 / 文档补齐（2026-12-26）**：`CheckListAppService.CalculateParamAsync` 改由 `IOdmNxCheckListEvaluationRouter` 路由（`OdmNx:Evaluation:Mode=Legacy|Host|Shadow`，默认 Legacy），新增 `OdmNxEvaluationAdapter` nested package/trace 映射与 `POST /api/odm-nx/legacy-evaluation/checklists/{id}/host` 验证入口；Demo Seed 增加 Binding 与 Draft 策略脚手架并新增 `Scripts/odm-nx-demo-seed.ps1`；Host 新增 `IConfigurationExportService` + `GET /api/odm-nx/config/export`、`IEvaluationOrchestrator.PreviewPlanAsync` + `POST /api/odm-nx/evaluation/plan`（plan-only）；规则 publish/activate 增加 actor fallback；新增 `docs/27-cycle0-demo-walkthrough.md`、`docs/28-port-and-data-mapping-template.md`；当前 Host 测试 **119** 个通过（Domain 24 / Authoring 9 / Application 15 / Infrastructure 71）。
- **前端实现文档（2026-12-26）**：新增 `docs/26-frontend-implementation-guide.md`，面向前端 `NX-lims-Client`（Vue 3 + Element Plus + Pinia + axios），包含两种响应信封解包、完整 `/api/odm-nx/**` 接口清单、枚举/ID 约束、API 封装示例、各配置/规则/求值/运行/影子对比页面实现细则与联调走查脚本。
- **配置查询/反查、条件编译与 P8-11 影子对比（2026-12-26）**：新增 Host `IConditionAuthoringApplicationService`（DSL/条件 JSON → `ConditionNode` 规范 JSON + 描述 + 诊断）、`IConfigurationReferenceQueryService`（跨需求/贡献/绑定/买家策略/发布快照/策略的引用反查）、`IShadowComparisonService`（中性旧 ParamSet 快照 vs Exchange 结果，容差/来源差异/分类覆盖）；Old Shell 新增分页搜索、下拉候选、`conditions/compile`、`references`、`POST /api/odm-nx/shadow/compare`；当前 Host 测试 **118** 个通过（Domain 24 / Authoring 9 / Application 15 / Infrastructure 70）；详见 `docs/24-host-configuration-shell.md`、`docs/25-p8-11-shadow-comparison.md`。
- **开发周期与 ODM 拆解复现计划（2026-12-25）**：新增 `docs/development-cycle-and-odm-decomposition-plan.md`，记录 ODM 不接受 DLL/文件夹注入约束下的折中路线（独立模块继续演进 → NX-lims 宿主与前端可视化演示 → 按 ODM 架构说明/数据库设计做映射 → 打散复现），包含 Cycle 0–3 目标/交付/验收、全部拆分的准备清单（端口与依赖映射、契约冻结、配置导出、数据/编码映射、Golden 基线与影子对比、验收门）、风险对策与待 ODM 提供的资料清单；计划说明，不改变代码与契约。
- **参数定义角色可见性优化建议（2026-12-26）**：新增 `docs/29-parameter-role-visibility-optimization.md`，针对参数定义页面混合展示输入字段（`BuyerCode`/`FiberContent`）与产出参数的问题，提出只读多角色视图方案（`LayerOutput` / `PolicyDerived` / `RequirementOutput` / `ExternalInput` / `HostInjected` / `Unreferenced`）、复用输入契约与引用反查的实现路径、前端列表/详情/筛选设计与验收标准；仅优化建议，未改代码、契约或数据库。
- **前端变更通知（2026-12-26）**：新增 `docs/30-frontend-change-notice-pilling-demo-rule-scope.md`，告知前端 Pilling Demo 规则作用域拆分：`StandardFamily:ISO-12945@1.0.0` 改为通用规则，新增 `Buyer:SFL_NGB_10001@1.0.0` 买家覆盖规则及 `BuyerManualPolicy.OverrideRuleSet`；说明 Demo Seed 步骤、Rule Workbench/Buyers/StandardFamily/Evaluation 展示预期与前端验收清单；接口契约不变，待后端 Demo Seed 修正实施。
- **Scope 模型清理与标准代码分离（2026-12-27）**：移除 `Standard` / `StandardFamily` / `ProcedureProfile` 的 `Role` 字段及 `ScopeRole` 枚举（标准/标准族层默认 Stage 40，能力提供者层默认 Stage 20，能力提供者决策与交换协议去掉 `role`）；`Standard` 新增 `StandardCode`（`standard_code` 唯一索引），与系统 `StandardId` 分离，Demo 使用 `StandardId=SFL_NB_CFT_10004`、`StandardCode=ISO 12945-1:2020`；同步旧 Web 契约/Adapter/迁移/Demo Seed/测试，新增 EF 迁移 `UpdateScopeRoleAndStandardCode`（`database/schema-v1.sql` 同步）与 `database/migration-scope-role-and-standard-code.sql`（先清数据再改表结构，待手动执行）。
- **后端改进落地（2026-12-27）**：① Demo Seed 规则作用域拆分已实现（标准族通用 DSL + `Buyer:SFL_NGB_10001@1.0.0` 买家覆盖规则 + `BuyerManualPolicy`；已有旧数据环境自动升版补丁版本并切换标准族 `RuleSetRef`，已验证 PillingCycle=2000、来源选中买家覆盖层）；② 新增参数目录用途只读服务 `IParameterCatalogUsageService` + 旧 Shell `GET /api/odm-nx/config/param-definitions/usage`（多角色 `LayerOutput/PolicyDerived/RequirementOutput/ExternalInput/HostInjected/Unreferenced`，支持 keyword/status/role 过滤）；③ 策略作用域校验：`RequirementPolicy` 仅允许 `Global/TestItem/Buyer`，`ApplicabilityPolicy` 拒绝 `ProcedureProfile`。当前 Host 测试 **120** 个通过（Domain 24 / Authoring 9 / Application 15 / Infrastructure 72）。

## 构建

```bash
cd "ODM-NX Host"
dotnet build "OdmNx.Host.sln"
dotnet test "OdmNx.Host.sln"
```

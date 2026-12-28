# 28 可拆解资产清单与端口/数据映射模板

对应阶段：**Cycle 0 交付物 / Cycle 2 ODM 拆解输入模板**。
相关文档：`docs/development-cycle-and-odm-decomposition-plan.md`、`docs/24-host-configuration-shell.md`、`docs/26-frontend-implementation-guide.md`、`database/schema-v1.sql`。

> 用途：把当前 `ODM-NX Core / ODM-NX Host / NX-lims-Server Shell` 中可迁移资产、依赖端口、数据库表与主数据编码逐项登记，供 ODM 架构师/数据库设计/业务方评审。**带「待填」的列由 ODM 侧在掌握目标架构后补充。**

## 1. 可拆解资产清单

| 资产 | 位置 | 可移植性 | 依赖 | 拆分/复现动作 |
|---|---|---|---|---|
| Core AST/求值语义 | `ODM-NX Core/src/ParamEngine.Core` | 高（纯 BCL，零宿主依赖） | 无 | 按 ODM 规范保留源码/迁移；语义用 golden 基线锁定 |
| Core 计算交换协议 v1 | `ODM-NX Core/contracts/evaluation-contract.v1.json`、`docs/04-integration-contract.md` | 高 | Core | 保留版本号；破坏性变更升级版本 |
| Host Domain 聚合 | `ODM-NX Host/src/OdmNx.Host.Domain` | 高（仅 BCL） | 无 | 关键业务模型与不变式；可整体迁移 |
| Host Application 用例/契约 | `ODM-NX Host/src/OdmNx.Host.Application` | 中高（依赖 Domain/Core） | 仓储端口、CLock、Core | 按端口替换基础设施后迁移 |
| Host Authoring | `ODM-NX Host/src/OdmNx.Host.Authoring` | 高（纯类库） | Core | DSL/结构化 DTO/规范 JSON 编译器；前端可复用模型 |
| Host Exchange 协议 | `ODM-NX Host/src/OdmNx.Host.Application/Exchange` + `contracts/host-evaluation-*.v1.schema.json` | 高 | Application | 冻结 v1；批/输入契约/影子对比分别版本化 |
| Host Infrastructure | `ODM-NX Host/src/OdmNx.Host.Infrastructure` | 中（EF Core / SQL Server） | 仓储端口 | 按 ODM DB/ORM 规范重写映射与 provider |
| Host 测试与夹具 | `ODM-NX Host/tests`（含 Pilling/标准逻辑夹具） | 高 | Host 各层 | 作为 golden 回归与 ODM 重写等价性基线 |
| Host 数据库脚本/文档 | `database/schema-v1.sql`、EF Migrations、`docs/01`~`05` | 中高 | SQL Server | 按 ODM 数据库规范转换 DDL/迁移 |
| 旧 Web Host 组合根 | `NX-lims-Server/Program.cs` | 低（NX-lims 专属） | 旧业务 + Host | 不迁移；ODM 重新组合 Host DI |
| 旧业务 ODM 适配器 | `src/Application/Service/OdmNxAdapter`、`src/Application/Interface/IOdmNx*.cs` | 低-中（旧类型边界） | 旧 CheckListItem/ConditionPool | 仅作参考/验证工具；ODM 实现自己的入口适配 |
| 旧 Web ODM Shell | `src/Application/Service/OdmNxShell`、`src/Web API/OdmNx` | 低-中 | 旧 host 认证/DB + Host | 仅作 NX-lims 并行运行门面；ODM 重写 API/权限 |
| 前端 ODM-NX 页面（待实现） | `NX-lims-Client`（建议 `Views/OdmNx`） | 中高（Vue 3） | `/api/odm-nx/**` | 按 ODM 前端规范替换 API/DTO 层，保留 DSL 编辑器与交互模型 |
| 前端实现指南 | `docs/26-frontend-implementation-guide.md` | 高 | — | 交付前端团队与 ODM 前端对接参考 |

## 2. 端口映射模板

> 填表规则：
> - 「NX-lims 当前实现」记录当前可运行实现，便于行为对照；
> - 「ODM 目标实现」填 ODM 工程中的提供者/适配器；
> - 「迁移方式」注明源码迁移、按规范重写或替换。

### 2.1 通用与运行时端口

| 端口/接口 | 职责 | NX-lims 当前实现 | ODM 目标实现 | 迁移方式 / 约束 |
|---|---|---|---|---|
| `IClock` | UTC 时钟 | `SystemClock`（Infrastructure） | 待填 | 保持 UTC |
| `IUnitOfWork` | 新库工作单元 | `HostUnitOfWork`（EF） | 待填 | 与 ODM 事务/日志约定对齐 |
| Core `IParamRuleSetProvider` | 按 Reference/Scope 提供规则集快照 | `ScopedRuleSetProvider`（查 `rule_set_publications`） | 待填 | 运行时只读已发布快照 |
| Core `IParamEngineTelemetry` | Core 遥测桥 | 旧宿主日志桥（见 `docs/19`） | 待填 | ODM 监控/日志接入 |
| `IParamEngineRuntime` | Core 规则集执行 | `ParamEngineRuntime`（Application 内组装 Core） | 待填 | 语义不可改 |
| `IEvaluationReplayRuntime` | 回放运行时（允许 Archived 快照） | `ReplayEvaluationRuntime`、`ReplayScopedRuleSetProvider` | 待填 | 与在线快照解析策略区分 |
| `IEvaluationRunStore` | 运行记录持久化/查询 | `EvaluationRunStore`（EF `evaluation_runs`） | 待填 | 注意留存/归档策略 |
| `ICapabilityProviderCatalog` | 能力提供者目录（Standard/Family/ProcedureProfile） | `CapabilityProviderCatalog`（EF） | 待填 | 需与配置查询一致 |
| `IApplicabilityOverrideAuthorizer` | N/A 强制适用授权 | `CallerAssertionApplicabilityOverrideAuthorizer` | 待填 | ODM 必须接真实权限/审计；支持端口注入 |
| 各聚合仓储接口（`IParamDefinitionRepository`、`ITestItemRepository`、`IStandardRepository`、`IStandardFamilyRepository`、`IProcedureProfileRepository`、`IBuyerRepository`、`ITestItemStandardBindingRepository`、`IRuleSetPublicationRepository`、`IRequirementPolicyRepository`、`IApplicabilityPolicyRepository`、`IRuleSetAuthoringDocumentRepository`） | 配置持久化/查询 | EF Core 实现（`Infrastructure/Repositories`） | 待填 | 按 ODM DB/ORM 规范重写；保持聚合边界 |

### 2.2 应用服务端口（Host Application）

| 端口/接口 | 职责 | NX-lims 当前实现 | ODM 目标实现 | 迁移方式 / 约束 |
|---|---|---|---|---|
| `IParamDefinitionService` / `ITestItemService` / `IStandardService` / `IStandardFamilyService` / `IProcedureProfileService` / `IBuyerService` | 主数据应用用例 | 同文件同名服务（Application/Services） | 待填 | 保持领域不变式 |
| `ITestItemStandardBindingService` / `IRequirementPolicyService` / `IApplicabilityPolicyService` | 绑定与策略用例 | 同名服务 | 待填 | 策略状态仅 Active 参与运行 |
| `IRuleAuthoringApplicationService` | 规则草稿/源文档/Preview | `RuleAuthoringApplicationService` | 待填 | DSL/DTO/规范 JSON 三入口 |
| `IConditionAuthoringApplicationService` | 条件编译（DSL→ConditionNode JSON） | `ConditionAuthoringApplicationService` | 待填 | 需求组激活条件/适用性条件共用 |
| `IRuleSetPublicationService` | 发布生命周期/列表 | `RuleSetPublicationService` | 待填 | Draft→Published→Active→Archived |
| `IEvaluationOrchestrator` | 分层编排/来源裁决/验收 | `EvaluationOrchestrator` | 待填 | 不依赖外部业务单据 |
| `IEvaluationRunService` | 求值+存储/详情/回放/当前配置重评估 | `EvaluationRunService` | 待填 | 回放不解析当前配置 |
| `IEvaluationBatchService` | 批量求值薄信封 | `EvaluationBatchService` | 待填 | 每项独立，不共享 Inputs |
| `IEvaluationInputContractService` | 输入契约导出 | `EvaluationInputContractService` | 待填 | 只读元数据 |
| `IConfigurationImportService` | 中性主数据/规则集导入（DryRun/Apply） | `ConfigurationImportService` | 待填 | 幂等跳过、严格 ID |
| `IConfigurationExportService` | 全量配置导出 JSON | `ConfigurationExportService` | 待填 | 含绑定/策略/源文档 |
| `IConfigurationReferenceQueryService` | 引用反查 | `ConfigurationReferenceQueryService` | 待填 | 停用/归档影响评估 |
| `IShadowComparisonService` | 旧 ParamSet vs 新结果差异对比 | `ShadowComparisonService` | 待填 | 中性，不依赖旧类型 |
| `ISelection/Resolver` 类（`IPackageSelectionResolver`、`IApplicabilityResolver`、`IEvaluationPlanResolver`） | 套餐/适用性/计划解析 | 同名 Resolver | 待填 | 可替换规则来源但不改语义 |

### 2.3 旧 Web Shell 端口（仅 NX-lims 并行期）

| 端口/接口 | 职责 | NX-lims 当前实现 | ODM 目标实现 | 迁移方式 / 约束 |
|---|---|---|---|---|
| `IOdmNxEvaluationPort` | 旧 CheckListItem/ConditionPool → ParamSet | `OdmNxEvaluationAdapter` | 不迁移（参考） | 旧业务真实接线入口 |
| `IOdmNxEvaluationTransport` | 进程内/Host 交换传输 | `InProcessOdmNxEvaluationTransport` | 不迁移 | 可替换为 HTTP 客户端 |
| `IOdmNxCheckListEvaluationRouter` | Legacy/Host/Shadow 路由 | `OdmNxCheckListEvaluationRouter` | 不迁移 | `OdmNx:Evaluation:Mode` 配置控制 |
| `IOdmNxCatalogConfigPort` / `IOdmNxRuleConfigPort` / `IOdmNxPolicyConfigPort` | 旧侧配置门面 | 对应 `OdmNx*ConfigAdapter` | 不迁移 | 前端/旧系统调用 Host 应用层 |
| `IOdmNxEvaluationRunPort` / `IOdmNxConfigurationQueryPort` / `IOdmNxShadowComparisonPort` / `IOdmNxDemoSeedService` | 运行/查询/影子/Demo 门面 | 对应 Adapter/Service | 不迁移 | ODM 重写自己的 HTTP/API 层 |

## 3. 数据库表映射模板（`odm_nx_host`）

通用约定：

- 主键：业务聚合 ID 为主键（业务 ID 为字符串并规范化，Guid 为主键用于绑定/策略/发布/运行）；详见各表；
- 时间：统一 UTC；审计列 `created_at_utc` / `updated_at_utc`（以及发布 `published_at_utc / activated_at_utc` 等）；
- ID 匹配：不区分大小写由应用层规范化 + SQL 排序规则共同保证；
- JSON 列：`rule_set_json`（规则快照）、`condition_json` / `activation_condition_json`（Core 条件 AST JSON）、`request_json` / `result_json`（运行记录）。

| 表名 | 职责/聚合 | 主键 | 关键字段 / JSON 列 / 约束 | ODM 目标表 | 迁移方式 / 备注 |
|---|---|---|---|---|---|
| `param_definitions` | 参数目录 | `param_name` | `value_type`、`allowed_values`、`status`、精度/单位 | 待填 | 主数据编码对照见第 4 节 |
| `test_items` | 测试项 | `test_item_id` | `name_en/name_chn`、`group`、`status` | 待填 | — |
| `test_item_requirement_groups` | 需求组（owned） | `id` + FK test_item | `group_key`、`role`、`activation_condition_json`、`required_capabilities` | 待填 | 唯一约束（test_item_id+group_key） |
| `test_item_parameter_requirements` | 参数需求（owned） | `id` + FK group | `param_name`、`missing_policy`、`default_value`、`source_precedence`、`is_sealed`、`is_eligible_as_condition` | 待填 | — |
| `standard_families` | 标准族 | `standard_family_id` | `role`、`rule_set_ref`、`status`、`provided_capabilities`、`source_priority` | 待填 | — |
| `standards` | 标准 | `standard_id` | `family_id`、`role`、`rule_set_ref`、`status`、`source_priority` | 待填 | — |
| `procedure_profiles` | 设备/程序配置 | `procedure_profile_id` | `role`、`rule_set_ref`、`status`、`source_priority` | 待填 | — |
| `standard_parameter_contributions` / `standard_family_parameter_contributions` / `procedure_profile_parameter_contributions` | 参数贡献（owned） | `id` | `param_name`、`is_default_producer`、`priority`、`required_inputs`、`is_sealed`、`is_eligible_as_condition` | 待填 | 与规则实际产出可能需一致性校验 |
| `buyers` | 买家 | `buyer_id` | `name`、`default_package_selection_policy`、`status` | 待填 | 旧买家编码对照 |
| `buyer_packages` | 套餐（owned） | `id` | `package_id`、`menu_name`、`package_code`、`version`、`status` | 待填 | 唯一约束（buyer+package_id） |
| `buyer_package_lines` | 套餐行（owned） | `id` | `line_id`、目标 TestItem/Standard/StandardFamily、`rule_set_ref`、`priority`、`is_default`、`capability_bindings` | 待填 | — |
| `buyer_manual_policies` | 买家 ManualPolicy（owned） | `id` | `policy_key`、`policy_type`、`rule_set_ref`、`target_scope`、`target_parameters`、`is_enabled` | 待填 | — |
| `rule_set_publications` | 规则集发布快照 | `id`（Guid） | `reference`（唯一）、`scope_type`、`scope_key`、`version`、`schema_version`、`content_hash`、`rule_set_json`、`status`、发布/激活审计 | 待填 | 内容不可变；Active 同作用域唯一（应用层保证） |
| `test_item_standard_bindings` | TestItem×Standard/Family 绑定 | `id`（Guid） | `test_item_id`、`standard_id/standard_family_id`（二选一）、`supplement_rule_set_ref`、`producer_preference`、`priority`、`status`、`effective_date_utc`、`capability_bindings` | 待填 | — |
| `test_item_standard_binding_requirements` | 绑定额外需求（owned） | `id` | 同参数需求字段 | 待填 | — |
| `requirement_policies` | 需求/控制层策略 | `id`（Guid） | `policy_key`、`scope_type`、`scope_key`、`rule_set_publication_id`、`is_enabled`、`status` | 待填 | 唯一约束（scope+policy_key） |
| `applicability_policies` | 适用性/N/A 策略 | `id`（Guid） | `policy_key`、`scope_type`、`scope_key`、`target_type`、`target_key`、`condition_json`、`outcome`、`reason_code/text`、`version`、`status` | 待填 | 唯一约束（scope+key+version） |
| `rule_set_authoring_documents` | 规则可编辑源文档 | `id`（Guid） | `rule_set_publication_id`（唯一）、`format`、`source_text`、`template_text`、`compiler_version` | 待填 | 与发布快照一对一溯源 |
| `evaluation_runs` | 中性运行记录 | `run_id`（Guid） | `test_item_id`、`buyer_id`、`standards_json`、`outcome`、`validation_status`、`request_json`、`result_json`、`trace_truncated`、时间 | 待填 | 确认是否迁移历史；含留存/清理策略 |

## 4. 主数据与编码映射模板

| 类别 | Host 编码示例 | 旧 NX-lims 对应 | ODM 目标编码 | 对齐规则/备注 |
|---|---|---|---|---|
| TestItem | `PFO_008` | 织物起球测试项 | 待填 | 区分测试项主编码与名称 |
| TestItem | `DIM_001` | 水洗尺寸稳定性 | 待填 | 同上 |
| ParamDefinition | `PillingCycle`、`Mode`、`BuyerCode`、`FiberContent` | 旧参数名/条件字段 | 待填 | 需列出全部参数对照 |
| StandardFamily | `ISO-12945` | 标准族 | 待填 | — |
| Standard | `ISO-12945-1` | 标准方法 | 待填 | — |
| Buyer | `SFL_NGB_10001` | 买家编码 | 待填 | 旧 Buyer 编码对齐 |
| BuyerPackage/Line | `PKG-WOVEN` / `L-W` 等 | 旧 Menu/套餐 | 待填 | 旧菜单口径需核对 |
| RuleSet Reference | `StandardFamily:ISO-12945@1.0.0` | 无（新规则体系） | 待填 | ODM 版本规则需保留 Reference 语义 |
| 纤维类别 | `Plant / Animal / Synthetic / ManMade` | 旧纤维库分类 | 待填 | 核对 FiberContent 数据形态 |
| 条件字段 | `BuyerCode`、`Mode`、`FiberContent`、`Manual.SelectedPackage.*` | 旧 ConditionPool 字段 | 待填 | 旧扁平路径与新数组结构差异需列映射 |

## 5. 配置迁移与核对清单

### 5.1 导出

```http
GET /api/odm-nx/config/export
```

导出包包含：

- `paramDefinitions`、`testItems`、`standardFamilies`、`standards`、`procedureProfiles`、`buyers`；
- `bindings`、`requirementPolicies`、`applicabilityPolicies`；
- `ruleSetPublications`（含规范 `ruleSetJson`、状态、哈希、发布/激活审计与 `authoringSource` 源文档）。

### 5.2 核对项

- [ ] 各表记录数一致（按实体类型统计）；
- [ ] 规则集 `contentHash` 一致；Active 作用域唯一；
- [ ] 规则源文档与发布快照一一对应；
- [ ] 主数据 ID 规范化（Trim/忽略大小写/长度）后无冲突；
- [ ] 参数定义状态与引用关系一致（Active 参数被需求/贡献/规则目标引用）；
- [ ] 买家套餐/套餐行目标引用与标准/标准族/规则集引用可解析；
- [ ] 绑定/策略作用域 key 格式一致（`BuyerPackageItem`=`packageId:lineId`；`TestItemStandardBinding`=`testItemId:target`）；
- [ ] 抽样跑通 Pilling 与标准逻辑夹具，结果与 NX-lims Host golden 基线一致；
- [ ] 运行记录是否迁移确认（若不迁，在 NX-lims 侧归档）。

### 5.3 导入能力边界

- 当前 `IConfigurationImportService` 支持主数据 + 规则集发布（DryRun/Apply、幂等）；
- `ProcedureProfile`、`Binding`、`RequirementPolicy`、`ApplicabilityPolicy` 及 `authoringSource` 已纳入 Export，但尚未纳入 `ConfigurationImportRequest`；ODM 初始化导入时需扩展 ODM importer 或补充 Host Import 支持。

## 6. 协议与契约冻结清单

| 契约 | 版本 | Schema/文档 | 兼容策略 |
|---|---|---|---|
| Core 计算交换协议 | v1 | `ODM-NX Core/contracts/evaluation-contract.v1.json`、`docs/04` | 破坏性变更升级版本 |
| Host External Exchange | v1（`1.0`） | `contracts/host-evaluation-exchange.v1.schema.json`、`docs/18` | 可选字段扩展；破坏性变更升 v2 |
| Host Batch | v1（`1.0`） | `contracts/host-evaluation-batch.v1.schema.json`、`docs/21` | 同上 |
| Host Input Contract | v1（`1.0`） | `contracts/host-evaluation-input-contract.v1.schema.json`、`docs/20` | 只读导出，新增字段需版本策略 |
| Shadow Comparison | 无独立 schema（DTO JSON） | `docs/25` | 新增字段兼容；分类枚举稳定 |

## 7. 待 ODM 确认的问题

1. ODM 目标分层/命名/DI/部署形态；
2. ODM 数据访问规范、表/列/索引/JSON 存储与迁移工具；
3. ODM 认证/授权模型与强制适用授权落点（`IApplicabilityOverrideAuthorizer`）；
4. ODM 日志/监控/遥测接入（`IParamEngineTelemetry`）；
5. ODM 主数据编码（参数名、测试项、标准、买家、纤维类别）与旧数据兼容策略；
6. ODM 前端框架/接口协议与本地化错误码规范；
7. 历史 `evaluation_runs` 留存与迁移策略。

## 8. 评审用法

- 架构评审：逐项填写第 2、3 节「ODM 目标实现 / ODM 目标表」与第 5.2 核对项；
- 数据评审：填写第 4 节编码映射并抽样核对；
- 拆解排期：按第 1 节资产可移植性批次推进（Core→Host Domain/Application→Authoring→Infrastructure→Shell/Front）。

# 08 Phase 8 候选拆分清单（逐项确认，已实现部分见状态列）

> 状态说明：本文件记录 Phase 8 的候选工作项与确认进度；**未标注“已确认并实现”的条目仍为待确认**，当前不实现、不建表、不改协议。
>
> 已确认的边界：**本轮 Phase 8 不实现旧宿主 `CheckListItem / ConditionPool → EvaluationRequest` 适配**（该适配留待后续专门阶段）。因此依赖旧 Web 宿主直接调用的影子切换、旧组合根接入等也不在本清单默认范围内。
>
> 2026-12-25 更新：上述旧宿主适配边界已被后续用户确认的旧 Web 宿主最小接入（`docs/19-legacy-web-host-integration.md`）更新——旧 `src` 内已存在 `IOdmNxEvaluationPort` + 进程内 P8-07 transport 适配器；P8-10 旧主数据导入已实现基础版；P8-09 旧规则转换已确认不实施；P8-11 影子对比仍需确认范围。

## 0. 总体分组

| 组 | 关注点 | 条目 |
|---|---|---|
| A. 运行时语义补齐 | 旧 `FinalGenerateAsync` / 补偿、校验、来源优先级、能力提供者、条件回流 | P8-01 ~ P8-05 |
| B. 运行记录与外部交换协议 | 中性运行快照、JSON 协议版本化、批量/多测试项请求 | P8-06 ~ P8-08 |
| C. 旧规则/数据迁移 | `ConditionPattern` 转换、旧配置导入、影子对比框架 | P8-09 ~ P8-11 |
| D. N/A 与覆盖的外部协议 | 授权凭证形态、N/A 输出约定、作用域粒度扩展 | P8-12 |
| **E. 新规则编写/注入器（优先）** | **规范 JSON / 结构化 DTO / 人类友好 DSL / 编译期模板宏 / 可编辑源 / 预览** | **A1 ~ A7（见 `docs/11-rule-authoring-injection.md`）** |

### 0.1 优先级调整（已确认）

- **E 组（新规则编写/注入器）优先级提前到 P8-03 之前**；其他 Phase 不取消。
- 独立类库：`OdmNx.Host.Authoring`（纯类库，不依赖 EF/旧宿主/CheckListItem）。
- 第一版入口：规范规则集 JSON + 结构化 DTO/Builder + 人类友好 DSL 三者一起。
- 编译期模板/宏承接旧 `Formula` 复用能力；最终发布只保留 Core AST JSON。
- 三种来源均保存可编辑源文档（`RuleSetAuthoringDocument`），草稿可回显、重编译、更新。
- 旧 `ConditionPattern` 不再作为新规则主链路前置；**P8-09 旧规则转换已确认不实施**，旧规则留在旧架构；P8-10 仅保留可选旧主数据导入。
- **E 组 A1 ~ A7 已实现（2026-12-24）**：见 `docs/11-rule-authoring-injection.md` 第 10 节。

## 1. 候选条目总览

| ID | 名称 | 是否涉及外部协议/库表 | 依赖 | 状态 |
|---|---|---|---|---|
| P8-01 | 需求满足性校验、缺失策略与默认值补偿 | 结果结构/诊断；无新表 | 无 | **已确认并实现**（见 `docs/09-p8-01-requirement-validation.md`） |
| P8-02 | 参数定义约束校验（类型/枚举/精度） | 结果结构/错误；无新表 | P8-01（可并行讨论） | **已确认并实现**（见 `docs/10-p8-02-parameter-validation.md`） |
| P8-03 | 参数来源优先级与 `Sealed` 冲突裁决 | 贡献/需求/作用域字段 + 结果来源协议 | P8-01 | **已实现**（见 `docs/15-parameter-source-resolution.md`） |
| P8-04 | `ProcedureProfile` 能力提供者选择 | 计划/结果协议；JSON 列 + `ProcedureProfile` 作用域 | 无 | **已确认并实现**（见 `docs/14-capability-provider-selection.md`） |
| P8-05 | 参数回流条件的可见性控制（旧 `IsEligibleAsCondition`） | 需求/贡献字段 + 计划协议 | P8-03 | **已确认并实现**（见 `docs/16-condition-visibility-p8-05.md`） |
| P8-06 | 中性 `EvaluationRun` 持久化与回放 | 新表/迁移 + 应用协议 | 无 | **已确认并实现**（见 `docs/17-evaluation-run-persistence.md`） |
| P8-07 | 外部交换协议 v1（`EvaluationRequest` / `EvaluationRunResult` JSON） | 契约 Schema + 版本化；无 HTTP | 与 P8-01~05 的字段相关 | **已确认并实现**（见 `docs/18-host-exchange-protocol.md`） |
| P8-08 | 多测试项/测点级批量求值协议 | 请求/结果协议；无新表 | P8-07 | **已确认并实现**（见 `docs/21-p8-08-batch-evaluation.md`） |
| P8-09 | 旧 `ConditionPattern` / `ValueComparer` → Core AST 转换器 | 无新表；工具/测试 | 无 | **不实施（已确认废弃）**：不转换旧规则，新规则使用 Host Authoring |
| P8-10 | 旧配置数据导入与新库校验报告 | 导入工具 + 差异登记；写新库表 | 无（不含规则转换） | **基础版已实现（仅旧主数据）**（Host 中性导入服务 + 旧 Web Shell，见 `docs/23-p8-10-legacy-master-data-import.md`） |
| P8-11 | 中性影子对比框架（旧 ParamSet vs 新 `EvaluationRunResult`） | 对比结果协议；无新表 | P8-10（可选主数据） | **最小实现已落地**（见 `docs/25-p8-11-shadow-comparison.md`） |
| P8-12 | N/A/OrderOverride 外部授权协议与 N/A 输出约定 | 请求授权字段 + 结果约定 | P8-01 | **已确认并实现**（见 `docs/22-p8-12-na-authorization.md`） |

## 2. 逐项详情

### P8-01 需求满足性校验、缺失策略与默认值补偿（已确认并实现）

- **状态**：已确认并实现，详见 `docs/09-p8-01-requirement-validation.md`。
- **已确认决策**：
  - 必填缺失仍返回 `EvaluationRunResult`，通过 `Validation` 区块标记人工裁定；
  - `UseDefault` 区分正常补值（无需裁定）与失败兜底（需人工裁定）；
  - `UseSupplementRule` 严格要求最终来源为匹配绑定补充层；`SourcePreference` 过滤来源；多补充层值冲突标记人工裁定；
  - `Diagnostics` 保持运行观察信息，需求验收使用结构化 `RequirementValidationItem`；参数定义约束校验留给 P8-02；
  - 多补充层冲突先标记冲突，不做自动裁决。

### P8-02 参数定义约束校验（类型/枚举/精度）（已确认并实现）

- **状态**：已确认并实现，详见 `docs/10-p8-02-parameter-validation.md`。
- **已确认决策**：
  - 只校验最终生成 `Parameters`（含默认值），不校验请求 `Inputs`；参数级 N/A 跳过；
  - 未知定义进入结构化 `ParameterValidationItem` + `NeedsManualReview`；非 Active 定义标记 `DefinitionInactive`；
  - 允许安全类型转换但不修改最终值；精度超限只标记不四舍五入；允许值比较字符串忽略大小写、数字按数值；
  - `ParameterValidations` 输出全部最终生成参数（含 `Valid`）；校验问题统一转人工 check。
### P8-03 参数来源优先级与 `Sealed` 冲突裁决（已实现）

- **状态**：已按推荐语义完整实现，详见 `docs/15-parameter-source-resolution.md`。
- **已确认语义**：`Sealed` 为单参数语义、仅产出时生效、可读不可覆盖、不向依赖参数继承；来源优先级独立于 DAG 执行 Stage；贡献层 `IsSealed`、需求层 `IsSealed`/`SourcePrecedence`、作用域 `SourcePriority` 均已持久化配置；来源冲突与同优先级冲突进入人工裁定，`EvaluationValidationResult.SourceConflicts` 输出，`ParameterResolution` 记录候选链。
- **保留边界**：规则级动作原子拒绝（拦截单动作时同规则其他动作仍可产出）与 N/A/sealed 优先级交互按 `docs/15` 记录。

### P8-04 `ProcedureProfile` 能力提供者选择（已确认并实现）

- **状态**：已确认并实现，详见 `docs/14-capability-provider-selection.md`。
- **已确认决策**：
  - 能力槽位需求由激活的 `RequirementGroup.RequiredCapabilities` 声明；需求组未激活时不解析提供者；
  - 提供者候选来自 `Standard` / `StandardFamily` / `ProcedureProfile.ProvidedCapabilities`；
  - 选择优先级：显式请求 `EvaluationRequest.CapabilitySelections` > 选中套餐行 `CapabilityBindings` > 买家 manual 控制输出 `CapabilityProvider.{Capability}` > `TestItemStandardBinding.CapabilityBindings` 默认 > 唯一 Active 候选；
  - 多候选无显式选择 → `HOST_CONFIGURATION_CONFLICT` + `CAPABILITY_PROVIDER_CONFLICT`；无可用提供者 → `HOST_MISSING_PRODUCER` + `CAPABILITY_PROVIDER_MISSING`；
  - 选中提供者加入 `EvaluationPlanSnapshot.Layers`，并在 `CapabilityProviderDecisions` 记录候选/选择来源/规则集引用；
  - `RuleSetScopeType` 新增 `ProcedureProfile = 8`，支持 `ProcedureProfile:<id>@<version>` 规则集发布；
  - `RequirementGroup.RequiredCapabilities`、`PackageItemLine.CapabilityBindings`、`TestItemStandardBinding.CapabilityBindings` 持久化为 JSON 列（迁移 `AddCapabilityProviderSelection`）。

### P8-05 参数回流条件的可见性控制（已确认并实现）

- **状态**：已确认并实现，详见 `docs/16-condition-visibility-p8-05.md`。
- **已确认决策**：
  - 默认可见（`IsEligibleAsCondition = true`），显式关闭；
  - 声明放在 `TestItemParameterRequirement` 与 `StandardParameterContribution`，不放在全局 `ParamDefinition`；
  - 隐藏参数同时从规则条件上下文的前序生成值同名 `Inputs` 中过滤；
  - 隐藏参数仍保留在 `Parameters`、`ParameterResolution`、需求验收与 P8-02 校验；
  - 某层 `RequiredInputs` 依赖隐藏参数 → 计划期 `HOST_CONFIGURATION_CONFLICT` + `CONDITION_NOT_ELIGIBLE`；
  - `CapabilityProvider.*` 内部保留控制键始终不进入规则条件上下文；
  - `ParameterResolution` 记录 `IsEligibleAsCondition`。

### P8-06 中性 `EvaluationRun` 持久化与回放（已确认并实现）

- **状态**：已实现，详见 `docs/17-evaluation-run-persistence.md`。
- **已确认决策**：
  - Host 拥有 `evaluation_runs` 表与 `IEvaluationRunStore` 端口；
  - 保存规范化 `request_json` + 完整 `result_json`（含 Plan）+ 查询摘要列；
  - 确定性回放使用保存的计划快照和精确规则集 Reference（允许 Archived），与当前配置重评估分离；
  - Trace 默认完整保存，超阈值裁剪并标记 `trace_truncated`；
  - 第一阶段只保存成功/NA `EvaluationRunResult`，不保存 `Result.Fail`。

### P8-07 外部交换协议 v1（`EvaluationRequest` / `EvaluationRunResult` JSON）（已确认并实现）

- **状态**：已实现，详见 `docs/18-host-exchange-protocol.md`。
- **已确认决策**：
  - 使用显式外部 DTO + mapper + `contracts/host-evaluation-exchange.v1.schema.json`；
  - 使用 `contractVersion + success + data/error` 信封；
  - 成功结果暴露完整中性投影（Plan / Validation / Resolutions / LayerExecutions / RuleTraces，trace 由 `traceLevel` 控制）；
  - P8-07 不新增 HTTP 端点，只提供进程内协议/映射/编解码；
  - 外部协议版本与 Core/规则集/运行记录版本独立；
  - 请求反序列化忽略未知字段，Schema 以 `additionalProperties: false` 记录规范形态。

### P8-08 多测试项/测点级批量求值协议（已确认并实现）

- **状态**：已确认并实现，详见 `docs/21-p8-08-batch-evaluation.md`。
- **已确认决策**：
  - Host 提供薄批量信封（独立批量契约 `host-evaluation-batch.v1.schema.json`，复用 P8-07 单条请求/结果/错误定义）；不进入 Core/Domain、不建表、不新增 HTTP；
  - 外层 `success` 表示批次被正常受理，逐项看 `items[].success`；`summary` 统计 total/succeeded/failed/requiresManualReview；
  - v1 不允许批次级共享 Inputs/套餐选择/能力选择，每项为完整独立的单条 P8-07 请求；
  - 按请求顺序逐项执行；单条请求非法/求值失败/未预期异常隔离为该项失败，不阻断后续；调用方取消则取消整批；
  - 默认最大批量 100（`EvaluationBatchOptions.MaxItems` 可配置）；每个成功/NA 条目仍独立写入 P8-06 `evaluation_runs`，批次本身不落库。

### P8-09 旧 `ConditionPattern` / `ValueComparer` → Core AST 转换器（不实施）

- **状态**：已确认不实施；旧规则继续留在旧架构运行，不再迁移为 Host 规则。
- **原因**：新 Host 规则使用 `OdmNx.Host.Authoring` 原生 DSL/JSON/DTO 编写和发布；强行转换旧规则会引入 `ValueComparer`、`CompositeCondition Not`、`AssignMatches`、`ExpressionTemplate` 等语义兼容负担，并污染 Host 规则模型。
- **落点调整**：旧 Web Shell 中不保留 ConditionPattern 转换器；旧 `Formula / ParamRule / ConditionPattern` 不读取、不转换。

### P8-10 旧配置数据导入与新库校验报告（基础版已实现，仅旧主数据）

- **状态**：基础版已实现，详见 `docs/23-p8-10-legacy-master-data-import.md`。
- **已实现范围**：
  - 旧库由 NX-lims-Server 旧 DbContext 读取，Host 不感知旧库；
  - Host Application 新增中性 `IConfigurationImportService`（DryRun/Apply、严格 ID 规范化与重复检测、单次保存、幂等跳过、冲突报告、原生规则集导入能力）；
  - 旧 Web Shell 仅映射主数据：`BasicItem / BasicStandard / BasicStandardFamily / BasicBuyer / BasicBuyerMenu / BasicMenuItem / BasicParamStructure`；
  - 不迁移旧 `BasicFormula / BasicParamRule / ConditionPattern`；`RuleSetPublications` 由旧 Shell 保持为空；
  - 提供 `/api/odm-nx/migration/dry-run` 与 `/api/odm-nx/migration/apply`；
  - 不建映射表，ID 严格按 Host 规范（Trim/忽略大小写/长度限制），规范化冲突/超长报告错误或告警；
  - 新规则通过 Host 原生配置链路（Authoring DSL/JSON/DTO + Publication）配置。

### P8-11 中性影子对比框架（最小实现已落地）

- **来源**：已确认“现有线上简单买家保留，作为影子验证基线”；但**不实现 CheckListItem adapter** 的前提下，可先做中性对比器。
- **若实现包含**：
  - 输入：旧链路 `ParamSet` 快照 + 新链路 `EvaluationRunResult`（或中性快照）；
  - 输出：参数差异、命中规则/来源差异、分类（旧 bug / 新 bug / 待确认语义 / 预期设计差异）；
  - 可脱敏差异报告与测试夹具；
  - 不依赖 `CheckListItem` 类型。
- **已落地范围（2026-12-26）**：Host 中性 `IShadowComparisonService`（参数容差比较、来源差异、差异分类/人工覆盖）；旧 Web Shell `POST /api/odm-nx/shadow/compare`；不依赖旧业务类型、不建表；详见 `docs/25-p8-11-shadow-comparison.md`。
- **仍需确认/后续问题**：
  1. Phase 8 是否先实现中性对比器，还是等 CheckListItem adapter 阶段一起做？
  2. 旧侧输入是旧 `ParamSet` 字典 + 可选规则命中快照，还是要求更完整的 trace？
  3. 差异分类枚举与报告输出格式（JSON/CSV/Markdown）？
  4. 哪些差异视为阻断切换，哪些可登记豁免？

### P8-12 N/A/OrderOverride 外部授权协议与 N/A 输出约定（已确认并实现）

- **状态**：已确认并实现，详见 `docs/22-p8-12-na-authorization.md`。
- **已确认决策**：
  - 新增中性 `IApplicabilityOverrideAuthorizer` 端口；注册端口时以端口结论为准，不注册时兼容调用方断言模式但要求 `AuthorizationReference` 非空；只支持 `ForceApplicable`，`ForceApplicable=false` 仍为无效指令；
  - `ApplicabilityDecision` / 外部 `applicabilityDecision` 增加可选审计字段 `authorizedBy / authorizationMethod / authorizedAtUtc`，保留原授权引用、覆盖原因与 `overriddenDecision`；exchange v1 保持 `1.0`，无数据库迁移；
  - 参数级与需求组级 N/A 统一写 `"N/A"` 到 `Parameters` 并保留 `NotApplicable` 验收项；需求组 N/A 展开组内需求为 `IsNotApplicable`，跳过组激活/能力槽位；TestItem / Standard 级 N/A 仍以 `Outcome + ApplicabilityDecisions` 表达，不合成参数；
  - 新增 `BuyerPackageItem` 与 `TestItemStandardBinding` 适用性策略作用域（ScopeKey 复用计划层约定），输入契约同步收集其条件字段；不新增 `RequirementGroup` 作用域，`ProcedureProfile` 作用域暂不扩展；
  - TestItem N/A 优先级最高；Outcome 顺序保持 TestItem N/A → NotApplicable、全标准 N/A → NotApplicable、部分标准 N/A → PartiallyNotApplicable、无剩余 N/A 且存在强制适用 → ForcedCompleted、否则 Completed。

## 3. 不在本清单（明确暂不实现）

- 旧宿主 `CheckListItem / ConditionPool → EvaluationRequest` 适配；
- 旧 Web 组合根注册新 Host 服务或替换旧调用链；
- 真实线上影子切换/灰度开关；
- 旧 `CheckList` 持久化结构改造；
- 业务外围模块（Order / DataSheet / Fiber / Template / Report / Mmt 等）迁移。

## 4. 讨论顺序建议

1. 先确认 A 组运行时语义（P8-01 ~ P8-05）；
2. 再确认 B 组协议/记录（P8-06 ~ P8-08）；
3. 再确认 C 组迁移（P8-09 ~ P8-11）；
4. D 组 P8-12 与 P8-01 关联，可在讨论 N/A/校验结果协议时确认。

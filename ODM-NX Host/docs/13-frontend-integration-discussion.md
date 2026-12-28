# 13 前端配置对接讨论：配置难度评估、对接约定与推荐做法

> 状态：**讨论稿（2026-12-25）**。本文只记录配置可维护性评估与前端对接方案的建议，**不代表已实现契约**；涉及新增接口/协议的部分需逐项确认后再排期。
>
> 相关文档：`docs/01` ~ `docs/05`（配置聚合）、`docs/06` / `docs/07`（运行时编排）、`docs/08`（Phase 8 候选清单，P8-04 / P8-07 等）、`docs/11`（规则编写）、`docs/12`（Pilling 走查）。
>
> 相关代码：`src/OdmNx.Host.Application/Contracts/*`、`src/OdmNx.Host.Application/Services/*`、`src/OdmNx.Host.Authoring/*`。

## 0. 范围与前提

1. 本文不涉及外层 Web 宿主 / 业务 shell 的实现，只讨论"配置能力本身是否好用、前端将来怎么接"。
2. 新 Host 目前是**类库 + DI 扩展**，没有 HTTP 项目，也没有对外 JSON Schema（对应 P8-07 尚未确认）。本文中的"协议"指**建议的契约形态**，落地时由外层 Web 宿主做薄适配。
3. 所有建议都以不破坏 `OdmNx.Host.Domain` / `OdmNx.Host.Application` 的依赖红线为前提；前端不直接依赖 Domain 实体，只消费 Application DTO 与稳定错误码。

---

## 1. 先给前端一个心智模型：配置对象全景

一次"可运行求值"需要配置 6~8 类对象并互相引用：

```text
ParamDefinition（参数目录：类型/允许值/精度/单位/状态）
        ▲ 被引用
TestItem（需求组/需求/缺失策略/激活条件）      Standard / StandardFamily / ProcedureProfile
        │                                              │
        │   TestItemStandardBinding（绑定 + 额外需求 + 补充规则集）
        │                                              │
        └──────────────► RuleSetPublication（版本化规则集快照）
                                ▲ 被引用
   Buyer（套餐/套餐行/手动策略）  RequirementPolicy  ApplicabilityPolicy
```

运行期编排只认"已发布快照 + 已配置关系"（详见附录 B）。前端配置页本质上是在维护这张引用图。

### 1.1 术语速查（给前端同学）

| 术语 | 大白话 |
|---|---|
| 作用域 Scope | 一套规则的归属：Global / TestItem / Standard / StandardFamily / Buyer / BuyerPackageItem / TestItemStandardBinding |
| 层 Layer | 本次求值要执行的一份已发布规则集快照（带作用域与引用） |
| 控制层 | Stage 0 的层，用来先算出"本次需要什么"（如 `RequiresPreWash`），其输出可激活需求组；排在普通层之前，避免"激活条件依赖还没算出来的值" |
| 普通层 | 算具体参数值的层（套餐行/标准/绑定补充/买家覆盖） |
| Stage | 层的固定优先级分档（0/10/20/25/30/40），决定同名参数的后写覆盖次序 |
| 依赖 DAG / 拓扑排序 | 根据 `RequiredInputs` / `ProvidedParameters` 建"谁先谁后"的图并排出执行顺序；缺提供者报 `HOST_MISSING_PRODUCER`，并列冲突或成环报 `HOST_CONFIGURATION_CONFLICT` |
| 需求 Requirement | 测试项要求产出哪些参数，以及缺失时怎么处理（UseDefault / RequireInput / UseSupplementRule / FailValidation） |
| 需求组 RequirementGroup | 一组需求 + 激活条件（条件为 Unknown 时保守不激活并记诊断） |
| 适用性 / N/A | 某标准/需求组/参数本次是否适用；不适用写 `"N/A"`（参数级）；授权强制适用会保留原 N/A 决策 |
| 发布快照 RuleSetPublication | 规则集版本的唯一身份 `Scope:Key@Version`，Draft → Published → Active → Archived，内容带 SHA-256 |
| 校验 Validation | 跑完后按需求契约和 ParamDefinition 做验收，缺失/冲突不抛异常，而是标记 `NeedsManualReview` 交人工裁定 |
| 人工裁定 | 结构化列出缺失、兜底、来源冲突等问题，由外层决定是否人工确认 |

---

## 2. 配置难度评估（按配置对象）

### 2.1 难度分级

| 配置对象 | 操作形态 | 难度 | 难点 |
|---|---|---|---|
| `ParamDefinition` | 表单 CRUD + 状态流转（Activate/Deprecate） | ★ 低 | 字段均为标量/列表（类型、允许值、精度、单位）；服务端校验完整 |
| `Standard` / `StandardFamily` / `ProcedureProfile` 基本信息 | 表单 CRUD | ★ 低 | 角色、所属标准族、状态、能力列表 |
| 参数贡献 `StandardParameterContribution` | 子表单（增删条目） | ★★ 中 | 需要理解 `IsDefaultProducer` / `Priority` / `RequiredInputs`（多生产者竞争与依赖输入）；配错要到运行期才暴露为 `HOST_MISSING_PRODUCER` / `HOST_CONFIGURATION_CONFLICT` |
| `TestItem` + 需求组 + 需求 | 主从表单 | ★★ 中 | `MissingPolicy`、`DefaultValue`、`SourcePreference` 需要业务解释；**需求组激活条件目前是裸 Core `ConditionNode` JSON**，没有 DSL 入口 |
| `Buyer` 套餐/套餐行/手动策略 | 主从表单 | ★★ 中 | 套餐行要选目标（TestItem / Standard / StandardFamily）、绑定 `RuleSetRef`、优先级、是否默认；套餐选择策略（ConflictError / ExplicitPick / Priority / EquivalentDedupe）需要用业务语言解释 |
| `TestItemStandardBinding` | 表单 + 额外需求子表 | ★★ 中 | 与需求组同构，另加补充规则集引用、生产者偏好、优先级 |
| `RequirementPolicy` / `ApplicabilityPolicy` | 表单 | ★★~★★★ | 作用域 + 规则集引用尚可；**`ApplicabilityPolicy.ConditionJson` 同样是裸 AST JSON**，且需理解 N/A 语义与目标类型/键 |
| 规则集编写（`RuleSetPublication`） | DSL 文本 / 结构化 DTO / 规范 JSON | ★★★ 高 | 三种入口定位不同（见第 3 节）；需要理解条件语义、三值逻辑、优先级/`stopOnMatch` |

### 2.2 真正的难度：跨聚合联动与校验后置

单个对象的表单都不难，配置人员真正的负担在于：

1. **联动多、步骤长**：参数目录 → 测试项需求 → 标准/贡献 → 规则集发布 → 绑定/套餐行/策略引用 → 发布启用，缺一环都跑不起来；
2. **校验后置**：
   - 发布/草稿阶段只做 Core `RuleSetValidator` 静态校验 + 所有 `AssignAction.TargetParameter` 必须是 Active `ParamDefinition`；
   - `StandardParameterContribution.ProvidedParameters` / `RequiredInputs` **没有**与规则集实际 `AssignAction.TargetParameter` 做反向比对；
   - DSL 中的字段路径（`FiberContent`、`f.Category`、`Manual.SelectedPackage.MenuName`）**没有**在编译期对照已有需求/上下文校验，拼错到运行期才表现为 `Unknown`/缺值；
   - 容易出现"每步保存都成功，跑起来才发现缺生产者或层级冲突"。
3. **缺查询与反查**：当前各应用服务基本只有 `GetAsync(id)` + 写操作，没有列表/分页/按状态筛选；也没有"某参数/某发布快照被哪些配置引用"的反查。

---

## 3. 规则编写三种入口的定位

| 入口 | 现状 | 建议定位 |
|---|---|---|
| 规范 JSON（`RuleAuthoringFormat.CanonicalJson`） | 编译器产物，Core AST `$type` 结构，固定 camelCase、无缩进 | **只读/审计/对比/复制**，不作为人工编辑格式，不建议在前端开放编辑 |
| 结构化 DTO JSON（`RuleAuthoringFormat.StructuredDtoJson`，`RuleSetAuthoringModel`） | 与 Core AST 1:1（`ConditionNode` / `AssignAction` 强类型）；后端按 `RuleAuthoringJson.Options` 反序列化 | **前端积木/表单编辑器的中间表示**；前端构建同构 JSON 回传编译；不建议要求用户直接手写 |
| DSL（`RuleAuthoringFormat.Dsl`） | Lexer/Parser/Lowering、行列诊断、`template` 宏、`if/let/switch/map/filter/...` | **面向工程师/方法人员的主要文本入口**；配合诊断与 Preview |

现有对前端很有价值的现成能力：
- 编译结果含 `Diagnostics`（`Code`、`Severity`、`Message`、`Format`、`Line`/`Column`、`Path`、`RuleId`）；
- 编译结果含 `Descriptions`（由 Core `ExpressionDescriber` 生成的条件与动作可读描述）；
- `PreviewAsync` 不落库、与正式发布共用编译管线，返回 `Parameters` + `RuleTraces` + `Diagnostics`；
- `GetForEditAsync` 原样回显 `SourceText` / `TemplateText` / `Format`，发布前草稿可反复编辑。

---

## 4. 前端对接约定建议

### 4.1 通用返回与错误约定

现有 `Result<T>` / `ApplicationError` 可直接映射为前端统一响应：

```text
Result<T> = { isSuccess: bool, value?: T, error?: ApplicationError }
ApplicationError = { code: string, message: string, details: string[] }
```

稳定错误码（`HostErrorCodes`）：

| Code | 含义 | 前端建议处理 |
|---|---|---|
| `HOST_INVALID_REQUEST` | 请求/输入非法 | 表单级校验提示 |
| `HOST_DOMAIN_RULE_VIOLATION` | 领域规则校验失败 | 展示 `details`（如规则校验问题） |
| `HOST_NOT_FOUND` | 目标不存在 | 提示刷新/引用失效 |
| `HOST_ALREADY_EXISTS` | 唯一约束冲突 | 定位重复字段 |
| `HOST_CONFIGURATION_CONFLICT` | 配置冲突（多套餐/多生产者/成环等） | 引导用户按 `details` 消歧 |
| `HOST_MISSING_PRODUCER` | 缺少必要生产者/提供者 | 引导补贡献或绑定 |
| `HOST_INTERNAL_ERROR` | 未预期错误 | 通用兜底 |

Authoring 诊断码：`AUTHORING_JSON_SYNTAX`、`AUTHORING_DTO_INVALID`、`AUTHORING_DSL_SYNTAX`、`AUTHORING_MACRO_NOT_FOUND`、`AUTHORING_MACRO_EXPANSION_ERROR`、`AUTHORING_FORMAT_UNSUPPORTED`，以及 Core `RuleSetValidator` 问题码（带 `Path`/`RuleId`）；Authoring 期语义校验使用 `PARAM_DEFINITION_NOT_FOUND` / `PARAM_DEFINITION_INACTIVE`。

建议：前端按 `code` 映射本地化文案，`message` 仅作兜底；诊断列表统一渲染 `换行/列 + 消息`，点击定位（DSL 用 `Line`/`Column`，JSON 用 `Path`）。

> 注意：P8-07 尚未确认，以上是**建议形态**，字段命名与枚举字符串化需在协议定型时统一（建议 camelCase + 枚举字符串 + 可选字段缺省不输出）。

### 4.2 表单型配置

- 直接以 Application DTO/Command 为表单模型；不要为了表单另造一套后端模型。
- **对接前需要补齐的 Query 端口**（当前缺失）：
  1. 各聚合的列表/分页/按状态与作用域筛选（仓储层已有 `ListByScope` 等，需要提升到服务契约）；
  2. 下拉候选接口：Active `ParamDefinition`、Active `Standard` / `StandardFamily`、某作用域可用的发布快照（Published/Active）、Active 绑定等；
  3. 引用反查：某参数/标准/发布快照被哪些需求、贡献、绑定、套餐、策略引用（用于停用/归档前的安全检查）。
- **发布管理展示**：`RuleSetPublicationDto` 已有 `Reference`、`Status`、`ContentHash`、时间与操作人；缺少按作用域列出版本历史、版本间 AST/DSL diff 的接口。

### 4.3 条件类配置：建议统一条件语言

现状：`RequirementGroup.ActivationConditionJson` 与 `ApplicabilityPolicy.ConditionJson` 都要求提交 Core `ConditionNode` AST JSON。

建议：
- **短期**：前端用条件树积木生成 AST JSON；后端沿用现有反序列化 + 校验，返回结构化诊断。
- **中期**：在 Authoring 或 Application 增加"条件编译入口"（复用现有 DSL Lexer/Parser/Lowering 输出 `ConditionNode` JSON），让规则、需求组激活条件、适用性条件共用一套条件语言，前端只维护一种条件编辑器。

### 4.4 规则编写工作台

推荐交互闭环：

```text
┌─ 编辑区 ───────────────────────────────┐
│ DSL 编辑器（行号/高亮）                 │
│   或 结构化积木（And/Or/Not/比较/In/...）│
│   复杂表达式降级为 DSL 片段              │
└───────────────┬────────────────────────┘
                │ 保存前自动 Preview（不落库）
                ▼
┌─ 反馈区 ───────────────────────────────┐
│ 诊断列表（码 + 行列/路径 + 消息）        │
│ 可读描述（Descriptions）                │
│ 样例输入表单 → Parameters + RuleTraces  │
└───────────────┬────────────────────────┘
                │
                ▼
  CreateDraft → GetForEdit / UpdateSource → Publish → Activate → Archive
```

要点：
1. **主编辑格式用 DSL**（面向人）；结构化积木只覆盖常见节点（比较、`In`、布尔组合、`exists`、简单赋值），嵌套表达式（`let` / `filter` / `map` / `switch`）不强行表单化，可降级为文本片段或源码编辑；
2. **结构化积木的 JSON 形状**直接采用 `RuleSetAuthoringModel` 同构结构（`version` / `schemaVersion` / `rules[]`，每个 rule 含 `ruleId` / `priority` / `isActive` / `stopOnMatch` / `condition` / `actions`），前后端共用一套模型，避免双份映射；
3. **Preview 是保存前验证的核心 API**：`PreviewRuleAuthoringCommand` 接收 `Format` / `SourceText` / `TemplateText` / `Conditions` / `TraceLevel`；前端可按 TestItem 需求与标准 `RequiredInputs` 自动生成样例输入表单字段；
4. **草稿可回显**：`GetForEditAsync` 返回 `SourceText` / `TemplateText` / `Format`，发布后源文档只读保留用于溯源；
5. **规范 JSON 不暴露编辑**，最多提供只读查看/复制/版本对比；
6. 模板/宏（`template`）只在编译期展开，发布快照中不保留名称；编辑模板通过草稿源文档更新并重新编译（内容哈希随之变化）。

### 4.5 配置自检与只读展示（建议新增）

1. **模拟编排（plan-only）**：只产出 `EvaluationPlanSnapshot`（包含哪些层、排序结果、层依赖、有效需求、诊断）而不真正执行规则。当前只有 `EvaluateAsync` 会实际执行。对配置页排查"为什么某个标准/规则层没进计划"极有价值（例如对应 P8-04 尚未实现时的现象：洗涤标准必须在请求 `StandardIds` 或套餐行/绑定/买家 manual 中显式出现，编排器不会按能力自动发现）。
2. **一致性检查**：
   - `StandardParameterContribution` 声明的 `ProvidedParameters` 与规则集快照实际 `AssignAction.TargetParameter` 是否一致；
   - 每层的 `RequiredInputs` 是否存在候选提供者（提前提示 `HOST_MISSING_PRODUCER` 风险）；
   - DSL/条件中的字段路径是否在已知参数/上下文中，至少给 Warning。
3. **配置总览视图**：以 TestItem 为中心展示"需求 → 关联标准/绑定 → 相关发布快照 → 买家套餐/策略"，降低跨聚合配置的认知负担。

### 4.6 对外协议（对应 P8-07，待确认）

- Host 运行时契约（`EvaluationRequest` / `EvaluationRunResult`）与配置 DTO 目前均为 C# 记录，无对外 JSON Schema；
- 建议：Application DTO 保持可直接序列化的形态（标量/枚举/嵌套 DTO，不泄漏 Domain 实体），统一 camelCase、枚举字符串、诊断码稳定；
- 是否提供 HTTP 端点、是否在现阶段定义 Schema，留待外层接入阶段再确认。

---

## 5. 后端缺口与优先级

| 优先级 | 缺口 | 影响 | 建议动作 |
|---|---|---|---|
| P0 | 各聚合列表/分页/筛选查询 | 前端列表页、下拉候选无法实现 | 扩展 Application Query 端口；先覆盖参数目录、标准、发布快照 |
| P0 | 规则工作台最小闭环 | 规则编写无法交付给非开发人员 | DSL 编辑 + 诊断 + Preview + 草稿/发布流转（现有服务已基本够用，主要缺前端与少量查询接口） |
| P1 | 条件语言统一（激活条件/适用性条件） | 裸 AST JSON 对前端不友好且易错 | 提供 DSL→ConditionNode 编译入口或统一条件构建器 |
| P1 | 一致性校验 + 字段路径 Warning | 配置错误后置到运行期 | 贡献↔规则产出比对；`RequiredInputs` 提供者预检 |
| P1 | 引用反查 | 停用/归档前无法确认影响面 | 增加按引用查询端口 |
| P2 | plan-only 模拟编排 | 配置排查困难 | 增加只出 `EvaluationPlanSnapshot` 的编排入口 |
| P2 | 发布版本历史与 diff | 版本管理展示受限 | 按作用域列表 + AST/DSL 文本 diff |
| P2 | 对外 JSON Schema / HTTP 协议 | 外层接入方式未定 | 结合 P8-07 确认 |
| 参考 | 运行期能力提供者选择（P8-04） | "按 Mode 自动选洗涤规则集"当前不支持 | 见第 6 节；配置页面需如实提示当前选择机制 |

---

## 6. 与运行期能力选择的关系（配置页需如实表达）

当前 `EvaluationPlanResolver` 只从以下来源枚举层（不按能力自动发现）：

1. 控制层 `RequirementPolicy`（Global / TestItem / Buyer + BuyerManual）；
2. 套餐行 `RuleSetRef`（Stage 10）；
3. 请求 `StandardIds` 中已选标准及其标准族（Stage 20/40）；
4. `TestItemStandardBinding.SupplementRuleSetRef`（Stage 25）；
5. `BuyerManualPolicy.OverrideRuleSet`（Stage 30）。

`Standard.ProvidedCapabilities` / `ProcedureProfile` 目前只是声明数据，`EvaluationPlanResolver` 尚未消费；"根据 `Mode = Washed-Sample Mode` 自动选择 ISO 6330 / AATCC 135 提供者层"属于 `docs/08` 的 **P8-04** 待确认项。

因此前端在配置/展示时应注意：
- "哪个标准/规则集提供某参数"是通过标准/标准族/绑定/套餐行/买家 manual 显式配置或请求传入 `StandardIds` 决定的，不存在隐式自动路由；
- 多提供者同时在场时，依赖裁决按 `IsDefaultProducer` 优先、`Priority` 最小；并列报 `HOST_CONFIGURATION_CONFLICT`；
- 若需要在配置页表达"某测试项×标准应使用哪套洗涤参数"，当前可行做法是固定引用（绑定补充规则集 / 买家 manual 规则集按 `Mode` 分支 / 套餐行规则集）或由上层在请求中传入已选标准；待 P8-04 实现后再支持能力槽位选择与 `CapabilityProviderDecision` 展示。

---

## 7. 建议推进顺序

1. **补齐查询与候选接口**（列表、分页、按状态/作用域筛选、引用反查）——这是所有前端配置页的前置；
2. **规则工作台 MVP**：DSL 编辑 + 行列诊断 + Preview + 草稿/发布流转，用现有 Pilling / 标准逻辑夹具作为模板；
3. **统一条件语言入口**（激活条件、适用性条件走 DSL/条件编译）；
4. **配置自检**：贡献↔规则产出一致性、字段路径 Warning、plan-only 预演；
5. **对外协议定型**（P8-07）：固定 DTO JSON 形态与版本兼容策略，再由外层 Web 宿主做薄适配。

判断：配置模型本身的底子（DTO、错误码、诊断、预览、版本生命周期）已具备，主要风险在**跨聚合引用、校验后置与查询缺失**。前端排期紧时优先做第 1、2 项即可跑通"基础配置 + 规则编写"；第 3、4 项决定用户能否"自己配对、自己排查"。

---

## 8. 待确认问题（供后续讨论）

1. 条件配置是否接受"统一用 DSL 文本"这一方向？若接受，激活条件/适用性条件的 DSL 片段是整条条件还是子表达式？
2. 结构化积木编辑器覆盖哪些节点？复杂表达式是否统一降级为 DSL 片段？
3. Preview 的样例输入是否由后端根据 TestItem 需求/标准 `RequiredInputs` 生成模板，还是前端拼装？
4. 是否新增 plan-only 模拟编排接口？归入 Host Application 还是 Authoring？
5. 配置一致性校验（贡献↔规则产出、字段路径）放在 Authoring 编译期、发布期还是配置自检接口？
6. 对外协议（P8-07）何时定型？是否需要同时在 Host 侧定义 JSON Schema 文件契约？
7. 错误消息目前以英文为主，前端是纯按 `code` 映射中文，还是同时维护中英文消息资源？

---

## 附录 A：现有配置写接口一览（供前端对接参考）

| 聚合 | 服务接口 | 写操作 | 查询现状 |
|---|---|---|---|
| `ParamDefinition` | `IParamDefinitionService` | Create / Update / Activate / Deprecate | Get(id) |
| `TestItem` | `ITestItemService` | Create / Update / ChangeStatus / Add·Update·RemoveRequirementGroup / Set·RemoveRequirement | Get(id) |
| `Standard` / `StandardFamily` / `ProcedureProfile` | `IStandardService` / `IStandardFamilyService` / `IProcedureProfileService` | Create / Update / ChangeStatus / SetContribution / RemoveContribution | Get(id) |
| `Buyer` | `IBuyerService` | Create / Update / ChangeStatus / Add·Update·RemovePackage / Add·Update·RemovePackageLine / Add·Update·RemoveManualPolicy | Get(id) |
| `RuleSetPublication` | `IRuleSetPublicationService` | Create / UpdateContent / Publish / Activate / Archive | Get(id) |
| `TestItemStandardBinding` | `ITestItemStandardBindingService` | Create / Update / ChangeStatus / Set·RemoveRequirement | Get(id) |
| `RequirementPolicy` / `ApplicabilityPolicy` | `IRequirementPolicyService` / `IApplicabilityPolicyService` | Create / Update / ChangeStatus | Get(id) |
| 规则编写 | `IRuleAuthoringApplicationService` | CreateDraft / UpdateSource / Preview（不落库）/ GetForEdit | GetForEdit(publicationId) |

> 所有服务均返回 `Result<T>`；缺失列表/分页/反查是当前的共性缺口。

## 附录 B：运行期求值链路摘要（配置展示用）

```text
EvaluationRequest
  → PackageSelectionResolver（套餐选择与冲突裁决）
  → ApplicabilityResolver（Active 适用性策略 + N/A + 授权强制覆盖）
  → ResolveControlLayersAsync（RequirementPolicy 控制层）
  → 执行控制层
  → ResolveAsync（需求组激活 + 绑定展开 + 组装各层 + 依赖 DAG 拓扑排序）
  → 逐层执行普通层（Core ParamEngineRuntime）
  → 参数级 N/A 写 "N/A"
  → P8-01 需求验收 + P8-02 参数定义校验
  → EvaluationRunResult（Outcome / Plan / Parameters / Resolutions / Traces / Diagnostics / Validation）
```

# 29 参数定义角色可见性优化：区分输入字段与产出参数

> 状态：**优化建议（2026-12-26）**。本文只记录问题、方案与验收标准，**不修改代码、契约或数据库**。
>
> 相关文档：`docs/01-param-definition.md`、`docs/10-p8-02-parameter-validation.md`、`docs/20-evaluation-input-contract.md`、`docs/24-host-configuration-shell.md`、`docs/26-frontend-implementation-guide.md`、`docs/27-cycle0-demo-walkthrough.md`。

## 1. 问题

前端 `Parameters`（参数定义）页面目前平铺展示 `ParamDefinition` 全量列表。以 Pilling Demo 为例，页面里同时出现：

| 参数名 | 实际角色 |
|---|---|
| `PillingCycle` | 规则产出参数 + TestItem 需求项 |
| `Mode` | TestItem 需求项（`UseDefault` 默认补值），也可能被条件读取 |
| `BuyerCode` | 规则条件里的**外部输入字段** |
| `FiberContent` | 规则条件里的**外部输入字段**（List） |

`ParamDefinition` 按设计只是"全局参数名册"（名称、值类型、单位、精度、允许值、展示名、状态），**不承载"输入/输出"角色**；角色由其他配置决定：

- 输出：`StandardParameterContribution.ProvidedParameters`、规则 `AssignAction.TargetParameter`、需求默认值；
- 输入：规则条件 / 值表达式中的 `FieldExpression`、`RequiredInputs`、需求组激活条件、适用性策略条件；
- Host 注入：`MenuName`、`Manual.*` 等内部上下文。

用户看到 `BuyerCode`、`FiberContent` 出现在参数定义页时，容易误以为它们是"会被计算/验收的参数"。需要在不改变模型语义的前提下，把这些角色显式展示出来。

## 2. 目标与非目标

### 2.1 目标

1. 在参数定义列表/详情中，明确标出每个参数的角色（可多角色），至少区分：
   - **产出参数**（规则层/标准贡献产出）
   - **策略产出**（Stage 0 控制策略产出）
   - **需求项/默认值输出**（TestItem 需求项，可被 `UseDefault` 填充）
   - **外部输入字段**（需要调用方在 `EvaluationRequest.Inputs` 提供）
   - **Host 注入字段**（`MenuName` / `Manual.*` 等）
   - **未被引用**（仅定义）
2. 支持按角色筛选、搜索，点击可查看"谁产出它 / 谁消费它 / 哪个测试项需要它"。
3. 不改变运行期求值、P8-02 校验、交换协议与数据库结构；角色是**只读派生视图**。

### 2.2 非目标

- 不在 `ParamDefinition` 上持久化 `Role` 字段（会与引用关系脱节、产生双写不一致）；
- 不改变 `ParamDefinition` 的领域语义（仍是全局名册）；
- 不要求每个外部输入字段都必须先建 `ParamDefinition`（保持 `INPUT_CONTRACT_FIELD_UNDECLARED` 为 Warning，不阻断）。

## 3. 角色定义（多标签）

一个名字可以同时具备多个角色，界面应显示**多枚徽标**而不是单选枚举：

| 角色代码 | 中文标签 | 判定来源（只读派生） |
|---|---|---|
| `LayerOutput` | 产出参数 | 规则集（非控制层）`AssignAction.TargetParameter`；`Standard/StandardFamily/ProcedureProfile.ProvidedParameters` |
| `PolicyDerived` | 策略产出 | Stage 0 控制层规则集（`RequirementPolicy` / `BuyerManualPolicy.RequirementPolicy`）的 `AssignAction.TargetParameter` |
| `RequirementOutput` | 需求项 | `TestItemParameterRequirement.ParamName` / Binding 额外需求；可带 `MissingPolicy`、`DefaultValue`、`IsRequired` |
| `ExternalInput` | 外部输入 | 被规则条件、`RequiredInputs`、激活条件、适用性条件引用，且没有任何产出声明；示例：`BuyerCode`、`FiberContent` |
| `HostInjected` | Host 注入 | 路径为 `MenuName` 或 `Manual.*`（一般不在 `ParamDefinition` 中，出现时标记并提示不需要业务填写） |
| `Unreferenced` | 未引用 | 以上来源均未命中 |

补充展示信息（不必作为角色）：

- `ConsumedBy`：被哪些规则条件/策略条件/`RequiredInputs`/激活条件引用；
- `ProducedBy`：被哪些规则集/贡献产出（附规则集引用、RuleId、作用域）；
- `RequiredBy`：被哪些 TestItem 需求组/需求项要求；
- 引用状态：有效（Active/Published/Active 快照） vs 草稿（Draft） vs 归档（Archived），建议分列展示，避免把草稿引用误认为生效引用。

### 3.1 Pilling Demo 的预期展示

| 参数名 | 角色徽标 | 来源/引用摘要 |
|---|---|---|
| `PillingCycle` | `产出参数` `需求项` | 产出：`StandardFamily:ISO-12945@1.0.0`；需求：`PFO_008/Base`（必填，RequireInput） |
| `Mode` | `需求项` | 需求：`PFO_008/Base`（UseDefault = `"Original-Sample Mode"`）；若被规则条件引用则追加 `外部输入/策略产出` 等标签 |
| `BuyerCode` | `外部输入` | 被规则条件 `BuyerCode == ...` 引用；由请求 `Inputs` 提供 |
| `FiberContent` | `外部输入` | 被规则条件 `filter/map(FiberContent, ...)` 引用；由请求 `Inputs` 提供；嵌套路径 `FiberContent.Category` 归一化到根字段 |

## 4. 已有可复用能力

Host 侧已经具备大部分底层数据来源，不需要重写解析逻辑：

1. **计算输入契约** `IEvaluationInputContractService`（`docs/20`）：
   - 已按 `ExternalInput / HostInjected / PolicyDerived / LayerOutput` 分类；
   - 已输出 `UsedBy`、`ProducedBy`、`Required`、`ConditionallyRequired`、`MissingPolicy`、`DefaultValue`、`RequirementGroups`；
   - 已通过 `ConditionFieldPathExtractor` 从规则 AST 提取字段路径（含 `filter/map/any/all` 变量归一化）。
   - 限制：它需要 `TestItem + Standard + Buyer + Package/Capability` 上下文，结果是"某场景下"的字段视图，不是全局目录视图。
2. **引用反查** `IConfigurationReferenceQueryService`（`docs/24`）：
   - 支持按 Parameter 查询被哪些需求/贡献/绑定/买家策略/发布快照/策略引用；
   - 适合做"全局目录视图"的引用来源。
3. **旧 Web 配置 Shell**：已有参数列表/查询端点、分页搜索、引用反查、输入契约 HTTP 入口，可直接扩展。

## 5. 方案建议（分阶段，均不改数据库）

> 实现状态（2026-12-27）：P1 已在 Host 落地——新增 `IParameterCatalogUsageService` / `ParameterCatalogUsageService`（只读派生多角色、引用来源、需求引用；支持按角色/状态/关键字过滤），旧 Web Shell 新增 `GET /api/odm-nx/config/param-definitions/usage`；未建表、未改 `ParamDefinition` 领域语义。前端按本方案接入即可。

### P0：前端先做轻量标注（不改后端）

利用已有接口组合出角色提示：

- 用 `GET /api/odm-nx/config/references?resourceType=Parameter&key={name}` 拿引用反查结果；
- 按引用类型初步映射：`Requirement*` / binding requirement → 需求项；`StandardParameterContribution` / 发布快照动作 → 产出参数；`ApplicabilityPolicy` / `RequirementGroup.ActivationCondition` / `Condition` → 外部输入（若同时无产出）；
- 在 Parameters 列表加 `角色` 列（徽标）、角色筛选、点击看引用列表；
- 局限：跨规则集 AST 字段提取不完整时可能漏判；场景相关字段（如只在某套餐/买家下引用）只能展示为"配置中存在引用"。

### P1（推荐）：Host 提供只读"参数目录用途"视图

在 Host.Application 新增只读查询服务（不建表、不改领域模型），例如：

```text
IParameterCatalogUsageService
  GetOverviewAsync(ParameterCatalogUsageQuery query)
  GetDetailAsync(string paramName)

ParameterCatalogUsageQuery
  Status?          // 按 ParamDefinition 状态过滤
  Role?            // 按角色过滤
  IncludeDraftReferences: bool = true
  Keyword / Offset / Limit

ParameterCatalogEntryUsage
  ParamName
  Definition: ParamDefinitionDto 摘要（类型/单位/精度/允许值/状态）
  Roles: IReadOnlyList<ParameterUsageRole>          // 多角色
  ProducedBy: IReadOnlyList<ParameterUsageReference>
  ConsumedBy: IReadOnlyList<ParameterUsageReference>
  RequiredBy: IReadOnlyList<ParameterRequirementReference>
  ReferencedByCount
  Diagnostics: IReadOnlyList<...>                  // 如仅重复定义/孤儿引用提示
```

实现要点：

- 汇总所有 `TestItem` 需求组/需求、`Standard/StandardFamily/ProcedureProfile` 贡献、`RuleSetPublication` AST（动作目标 vs 条件/值字段，复用 `ConditionFieldPathExtractor`）、`RequirementPolicy`/`ApplicabilityPolicy` 条件、`TestItemStandardBinding` 额外需求/能力绑定、`Buyer`/`PackageItemLine` 引用；
- 区分控制层规则集（→ `PolicyDerived`）与普通层（→ `LayerOutput`）；
- 区分引用对象状态（Active/Published/Active vs Draft vs Archived/Deprecated），分别输出；
- 对嵌套字段路径取根字段（`FiberContent.Category` → `FiberContent`），忽略 `Manual.*`/`CapabilityProvider.*` 等内部保留路径；
- 不改变现有 `ParamDefinitionService` 与交换协议；旧 Web 在 `OdmNxConfigurationController` 增加只读端点（如 `GET /api/odm-nx/config/param-definitions/usage`、`/{paramName}/usage`），旧侧 DTO 不引用 Host 类型。

### P2（可选，性能/缓存考虑）

- 如配置规模导致全量扫描慢，可在 Host.Infrastructure 增加只读缓存或物化视图（仍非 `ParamDefinition` 持久化角色字段）；首版不建议。

## 6. 前端展示设计

### 6.1 列表页（Parameters）

- 页头文案改为"参数与字段目录"，加一句说明：**角色由需求/贡献/规则/策略的引用关系推导，参数定义本身只描述类型与元数据**；
- 列：参数名、类型、单位/精度、展示名、状态、**角色（多徽标）**、**引用数/来源摘要**、操作；
- 顶部筛选：
  - 全部 / 产出参数 / 策略产出 / 需求项 / 外部输入 / Host 注入 / 未引用；
  - 状态筛选（Draft / Active / Deprecated）；
  - 关键字搜索（名称/展示名）；
- 徽标颜色建议：产出参数（绿）、策略产出（青）、需求项（蓝）、外部输入（橙）、Host 注入（灰）、未引用（红/灰）；
- 行操作：查看详情、查看引用、必要时跳转到对应配置页（规则工作台/测试项/贡献）。

### 6.2 详情抽屉

分区块展示：

1. **基本信息**：类型、单位、精度、允许值、状态、展示名/描述；
2. **角色与来源**：
   - 产出位置：规则集引用 + 规则 ID + 动作目标；或贡献作用域；或需求项（TestItem/组/缺失策略/默认值）；
   - 消费位置：规则条件字段、激活条件、适用性条件、`RequiredInputs`；
   - 引用状态标签（有效 / 草稿 / 归档）；
3. **测试项需求**：哪些 TestItem/需求组要求它，是否必填、`MissingPolicy`、默认值；
4. **输入契约预览（可选）**：选择 TestItem+Standard+Buyer+套餐后调用现有 `input-contract`，展示该字段在该场景下的 `Source` / Required / UsedBy / ProducedBy；
5. **引用反查**：复用现有引用反查列表。

### 6.3 新建/编辑参数时的提示

- 表单里提示："参数定义只描述类型与元数据；它是产出参数/输入字段/需求项由后续配置决定"；
- 如果用户在别处被引用但未建定义，可在列表顶部或输入契约诊断中提示"外部字段未声明（Warning）"，提供一键跳转新建。

## 7. 边界与判定规则

| 场景 | 建议处理 |
|---|---|
| 同一个参数既产出又被条件读取（如 `Mode` 被策略产出后又被规则读取） | 显示多个角色徽标；不强行选主角色 |
| 只在草稿/归档规则集里被引用 | 显示角色但标记"草稿引用"/"归档引用"，并可筛选"仅有效引用" |
| 只在 Draft 状态的策略/买家手动策略里引用 | 同上，按引用对象状态标注 |
| `Manual.*` / `MenuName` | 标为 `HostInjected`；提示由 Host 注入，不需要业务在 `Inputs` 中填写 |
| `CapabilityProvider.*` | Host 内部保留键，不作为参数目录角色展示 |
| 嵌套路径 `f.Category` / `FiberContent.Category` | 归一化到集合根字段 `FiberContent` |
| 需求组 `UseDefault` 且无规则产出（如 `Mode`） | 标为 `需求项`（可附加 `默认值` 说明），不算规则产出 |
| 仅 `RequiredInputs` 声明、未在规则条件中出现 | 标为 `外部输入`（被依赖输入引用） |
| `ParamDefinition` 无任何引用 | 标为 `未引用`，提示可能已废弃或待接入 |
| 参数已 Deprecated 但仍被引用 | 显示角色 + 警告"已废弃但仍被引用" |

## 8. 验收标准

1. 参数定义列表能按角色筛选；`BuyerCode`/`FiberContent` 显示为"外部输入"，`PillingCycle` 显示"产出参数 + 需求项"，`Mode` 显示"需求项"；`Manual.*`（如出现）显示"Host 注入"；
2. 详情能看到产出位置/消费位置/测试项需求引用，且与现有引用反查、输入契约结果一致；
3. 角色推导为只读、确定性、可单测：新增 Host Application 单元/集成测试覆盖上述判定规则和 Pilling Demo 配置；
4. 不修改数据库结构、不影响现有运行期求值/P8-02/Exchange 协议；现有 119+ 测试保持通过；
5. 前端展示不要求用户理解 `ParamDefinition` 领域模型即可分辨"输入字段"和"计算参数"。

## 9. 建议落地顺序

1. 先确认 P1 的 `ParameterCatalogEntryUsage` 字段与角色定义（与前端对齐徽标/筛选项）；
2. Host.Application 增加只读查询服务 + 单元测试（复用 `ConditionFieldPathExtractor` 与引用查询）；
3. 旧 Web 配置 Shell 增加端口/Adapter/Controller 端点与旧侧 DTO；
4. 前端 Parameters 页接入列表角色列、筛选、详情抽屉；
5. 视需要补 `input-contract` 场景预览联动与"未声明字段一键新建"。

## 10. 补充优化项：`StandardFamily.Role` 与调度层级解耦

> **实施状态（2026-12-27）**：已移除 `Standard` / `StandardFamily` / `ProcedureProfile` 的 `Role` 字段及 `ScopeRole` 枚举；标准/标准族规则层统一 Stage 40，能力提供者层（Standard/StandardFamily/ProcedureProfile 作为能力提供者时）统一 Stage 20；能力提供者决策/外部交换结果去掉 `role` 字段；相关测试与旧 Web Shell DTO/Adapter 已同步。

> 讨论中确认的模型清理项，与第 1~9 节的参数角色可见性一并纳入优化清单；本轮不改代码/表结构。

### 10.1 问题

当前 `StandardFamily` 复用了 `ScopeRole`（`TestMethod / Preparation / EquipmentProfile / BuyerManual / Other`），并参与调度：

- 标准/标准族层：`Role == Preparation` → Stage 20，其他 → Stage 40；
- 能力提供者层：`Preparation / EquipmentProfile` → Stage 20，其他 → Stage 35。

这混淆了三个不同概念：

1. **作用域类型**（Standard / StandardFamily / ProcedureProfile）——已由实体类型本身表达；
2. **调度层级**（哪一层先跑/后跑）——属于本次求值计划的属性，不应由标准族自己声明；
3. **方法语义**（TestMethod / Preparation）——对具体标准或设备档案有意义，但标准族是共享容器，族内标准可能承担不同角色，族级写死一个角色不合理。

同时，`StandardFamily` 可选 `BuyerManual` / `EquipmentProfile` 没有实际语义：买家 manual 实际由 `Buyer.ManualPolicies` 表达；设备档案有独立 `ProcedureProfile` 作用域，选了只是在枚举上"能选"，运行期无特殊行为。

**`ProcedureProfile.Role` 同样属于冗余/不合理字段**：`ProcedureProfile` 本身就是"设备/程序配置"，类型已表达 `EquipmentProfile`（默认值）；运行期只用到 `Preparation`/`EquipmentProfile` → Stage 20、其余 → Stage 35，`TestMethod`/`BuyerManual` 等值没有意义。它属于与标准族 `Role` 一起清理的同一类问题。

### 10.2 目标模型建议

- `StandardFamily` **不再使用 `Role`**（或仅保留类型区分，不参与调度推导）；
- `ProcedureProfile` **不建议保留 `Role`**（类型本身即设备档案；如确实要区分"预处理程序"，应使用显式调度层级/使用方式表达）；
- 调度层级改为显式/由使用场景决定，候选方案：
  - **方案 A（推荐）**：在规则发布/参数贡献或计划层显式声明调度层级（如 `ScheduleStage` / 层排序键），与作用域类型分离；
  - **方案 B**：由使用场景在计划解析期决定——能力槽位触发（Preparation/EquipmentProfile 提供者前置）、标准族被选中时默认普通测试层级（Stage 40），特定 `TestItemStandardBinding` / 套餐行可覆盖层级；
  - **方案 C**：两者结合——默认按使用场景推导，允许绑定/规则配置显式覆盖。
- `Standard` / `ProcedureProfile` 可保留语义角色（TestMethod / Preparation / EquipmentProfile），或者同样迁移到统一的"调度层级"概念；至少标准族不再承担"自己决定阶段"的职责。

### 10.3 过渡与兼容

- 现有配置在改造前保持原行为：`Role == Preparation` → Stage 20，其他 → Stage 40（能力提供者按现规则）；
- 需要同步评估：Domain `StandardFamily`、DTO/Command、EF 映射与迁移（字段弃用或保留兼容）、旧 Web 侧 DTO/Adapter、前端 `StandardFamilyPage`、配置导入/导出、迁移映射、测试；
- 建议迁移策略：先将 `Role` 标记为"仅兼容/不推荐"，前端限制可选值；新模型落地时按"原 Preparation → 新调度层级 20，其余 → 默认层级"做数据迁移。

### 10.4 近期可先做的轻量约束（不改模型）

> 2026-12-27：后端已先加策略作用域校验——`RequirementPolicy` 仅接受 `Global / TestItem / Buyer`（其他返回 `REQUIREMENT_POLICY_SCOPE_TYPE_UNSUPPORTED`），`ApplicabilityPolicy` 拒绝 `ProcedureProfile`；**`Standard / StandardFamily / ProcedureProfile` 的 `Role` 字段已全部移除**：标准/标准族层默认 Stage 40，能力提供者层默认 Stage 20；`ScopeRole` 枚举已删除（详见下方实施记录）。
- 前端：Standard / StandardFamily 的 `Role` 下拉只提供 `TestMethod / Preparation / Other`（按需收敛），`ProcedureProfile` 默认 `EquipmentProfile`，不提供 `BuyerManual`；
- 服务端：可在创建/更新时对明显无意义组合给出校验或 Warning（例如标准族使用 `BuyerManual`、ProcedureProfile 使用 `TestMethod`/`BuyerManual`）。

### 10.5 验收标准

1. 标准族配置页不再要求用户为"共享规则容器"选择方法角色，或选择不再影响调度推导；
2. `ProcedureProfile` 配置页不再要求/依赖 `Role` 决定调度（或仅保留兼容字段，不参与计算）；
3. 调度层级可由计划/规则/绑定显式控制，或按使用场景稳定推导，现有配置迁移后 Stage 与原行为一致；
4. `BuyerManual` / `EquipmentProfile` 不再出现在不应选择的作用域下拉中；
5. 现有回归（Pilling、标准逻辑夹具、来源裁决等）结果不变，文档与映射说明同步更新。

### 10.6 开放问题

- 调度层级应挂在 `RuleSetPublication`、`StandardParameterContribution` 还是 `TestItemStandardBinding` / 套餐行？
- 同一个标准族在不同测试项中承担不同调度位置时，覆盖配置放在绑定层还是计划策略层？
- `Standard` / `ProcedureProfile` 的 `Role` 是否也统一迁到"调度层级"概念，还是保留语义角色？（倾向：`Standard` 不再用 `Role` 决定调度，见第 11 节；`ProcedureProfile` 不保留 `Role`）
- 过渡期是否直接移除 `StandardFamily.Role` / `ProcedureProfile.Role` 字段，还是保留并标 Deprecated？

## 11. 补充优化项：`Standard` 身份与标准代码分离 + 移除 `Standard.Role`

> **实施状态（2026-12-27）**：`Standard` 已新增 `StandardCode` 值对象/`standard_code` 列（唯一索引），`StandardId` 作为系统稳定标识；`RuleSetRef`/Binding/Policy 等继续按 `StandardId` 引用。Demo 中使用 `StandardId = SFL_NB_CFT_10004`、`StandardCode = ISO 12945-1:2020`；新增迁移 `UpdateScopeRoleAndStandardCode` 与 `database/migration-scope-role-and-standard-code.sql`（先清数据再变更表结构）。`StandardFamily` / `ProcedureProfile` 暂未拆 Code 字段。

> 与第 10 节同类，属于领域模型清理项，一并纳入优化清单；本轮不改代码/表结构。

### 11.1 问题一：`Standard.Role` 也应移除

与标准族的讨论结论一致：**标准不应该自己决定调度层级**。

- 当前 `Standard.Role`（`TestMethod / Preparation / EquipmentProfile / BuyerManual / Other`）在计划解析中仅用于判断 `Preparation` → Stage 20，其余 → Stage 40；在能力提供者中用于 `Preparation / EquipmentProfile` → Stage 20，其余 → Stage 35；
- 这同样把"作用域类型 / 方法语义 / 调度位置"三件事混在一起；一个标准可能既被当测试方法用、又在别的测试项里作为准备步骤被引用，固定写在标准上的 `Role` 无法表达"按使用场景决定调度"；
- 目标：**移除/弃用 `Standard.Role`**，调度层级改为由规则发布/贡献/绑定/能力槽位/计划策略显式决定（与第 10 节方案一致）；`BuyerManual`、`EquipmentProfile` 不应出现在标准可选角色中；
- 如仍需保留"方法语义"（TestMethod/Preparation）用于展示，应作为不参与调度的独立描述字段，或统一迁入新的调度层级概念，避免再次混用。

### 11.2 问题二：`StandardId` 与 `StandardCode` 语义混淆

当前 `StandardId`（值对象）直接使用人工标准编号作为主键/业务标识，例如：

```text
StandardId = "ISO-12945-1"        // 实际是标准代码
RuleSetRef = "Standard:ISO-12945-1@1.0.0"
```

这把**系统定义的内部 ID**和**人工可读的标准代码**混为一谈，会带来问题：

- 标准代码可能包含版本年份（如 `ISO 12945-1:2020`）或换版，改代码会波及所有引用（绑定、贡献、策略、规则集作用域键、`RuleSetRef`、能力提供者引用等）；
- 系统 ID 应稳定不可变，便于跨系统/ODM 映射、审计与关联；标准代码应可维护/可显示、唯一即可；
- RuleSetReference、能力提供者引用字符串、前端下拉值都可能把不稳定的标准代码固化进引用。

目标模型：

| 字段 | 含义 | 示例 |
|---|---|---|
| `StandardId` | **系统定义的稳定标识**，创建后不可变 | `SFL_NB_CFT_10004` |
| `StandardCode` | 人工标准编号/代码，唯一（按需可含年份/版本） | `ISO 12945-1:2020` |
| `Name` / `Description` 等 | 展示信息 | `Pilling resistance — Martindale` |

其他引用（Binding、Policy、Contribution、RuleSetPublication.ScopeKey、`RuleSetRef`、能力提供者 `Standard:<id>`）统一使用 `StandardId`；`RuleSetRef` 变为例如：

```text
Standard:SFL_NB_CFT_10004@1.0.0
```

（标准族同理，建议 `StandardFamilyId` 与 `StandardFamilyCode` 也按此模式分离，避免下次再犯。）

### 11.3 影响范围（待实施时同步）

- Domain：`StandardId` / `StandardCode` 值对象、`Standard` 聚合身份与不变式（代码唯一、ID 不可变）、`StandardFamily` 同类拆分（建议）；
- Application：DTO/Command/查询（按 `StandardCode` 查找 → 返回 `StandardId`）、绑定/策略/规则作用域校验；
- Infrastructure：EF 映射与迁移、唯一索引（`standard_code`）、配置导入/导出与旧主数据迁移映射（旧 `ISO-...` 代码需映射到新系统 ID + 保留 Code）；
- 旧 Web 配置 Shell / 导入导出 / 影子对比 / 迁移报告；
- 前端：Standard 页面展示 `StandardCode + Name`，但请求与引用使用 `StandardId`；下拉显示"代码 + 名称"，不把 `StandardId` 暴露成可读代码；测试项/标准绑定/规则工作台的作用域 Key 选择需相应调整；
- 夹具与文档：Pilling/标准逻辑夹具中的 `ISO-12945-1` 等引用需迁移为新 ID + Code 文案；`RuleSetRef` 示例同步更新。

### 11.4 迁移与兼容建议

- 先新增 `StandardId`/`StandardCode` 字段并回填（旧代码 → `StandardCode`，新分配系统 ID）；
- 旧配置中的 `Standard:ISO-12945-1@1.0.0` 类引用需要映射表转换到新引用，或保留旧引用别名过渡；
- 分阶段切换：读取兼容双字段 → 写入新字段 → 移除旧 `Id=Code` 语义；`Standard.Role` 先标 Deprecated/前端收敛选项，再移除；
- 迁移报告列出无法映射/重复代码/引用冲突项。

### 11.5 验收标准

1. 新建标准时必填系统 `StandardId` 与 `StandardCode`，两者分开存储；`StandardCode` 唯一，`StandardId` 不可变；
2. 绑定、策略、贡献、规则集作用域、`RuleSetRef`、能力提供者引用均使用 `StandardId`，改 `StandardCode` 不破坏已有引用；
3. `Standard.Role` 不再决定调度（移除或标 Deprecated），调度层级按第 10 节方案由计划/绑定/贡献决定；
4. 前端与导出/导入/迁移/夹具全部适配并回归通过，Pilling 结果不变；
5. 文档（`docs/03`、`docs/12`、`docs/24`、`docs/26`、`docs/27` 等）同步更新 ID/Code 示例。

### 11.6 开放问题

- 系统 `StandardId` 的编码规则由谁分配（Host 生成 UUID/短码，还是沿用 ODM/旧系统主键）？
- `StandardCode` 是否包含年份/版本，还是拆成 `Code` + `Edition/Year` 两个字段？
- `StandardFamily`、`ProcedureProfile` 是否同步采用 `Id + Code` 模式？
- 旧 `Standard:ISO-12945-1@1.0.0` 形式的 `RuleSetRef` 是保留别名过渡，还是发布新版本一次性迁移？

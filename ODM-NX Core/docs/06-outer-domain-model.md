# 外层领域模型设计文档

> 定位：由内到外指引 NX-lims / ODM 宿主侧的配置域模型设计。
> 本文档放在 `ODM-NX Core` 中，是因为 Core 的边界最纯净、语义最稳定，可以反过来约束外层模型；
> 本文档不改变 Core 的计算语义与协议，只讨论宿主侧“参数、需求、生产、结果”如何归属与编排。

---

# 第一章 思考指引

> 本章完整记录当前对外层领域模型的核心判断与讨论结论，作为后续设计的思考指引。

现在继续把旧宿主的 `Coordinator / ParamRule / ParamStructure` 硬往新 Core 上搬，价值不大，反而会把旧模型里不够合理的地方固化下来。**Core 已经稳定，接下来真正值得设计的是外层领域模型：参数、需求、规则、标准、测试项、买家、检测单各自应该拥有什么。**

当前“参数个数、需求定义放在 Item 下面是否正确”“Standard 只提供标准涉及逻辑生成的参数、Item 需要额外参数集时去哪里生成/调用哪个 Standard 下辖的 Rule”等问题，指向同一个根因：

**旧模型把“参数定义、参数需求、参数生产、参数取值/覆盖”混在了 `TestItem / ParamStructure / ParamRule` 里，导致“谁负责提供这个参数”没有唯一的归属。**

## 1.1 先把四个概念拆开

| 概念 | 回答什么问题 | 应该归谁 |
|---|---|---|
| **参数定义 Definition** | 这个参数是什么：名称、类型、单位、精度、显示、允许值 | 全局参数目录（ParamDefinition） |
| **参数需求 Requirement** | 某次测试/某个测试项需要哪些参数、是否必填、缺失时是报错还是人工补录 | TestItem 的输出契约；具体检测场景可由绑定/检测单快照 |
| **参数生产 Producer** | 这个参数的值由谁算出来、由哪些条件/规则算出 | 按来源分属：Standard（方法逻辑）、TestItem Supplement（项级补充）、Buyer（买家覆盖） |
| **参数实例/结果 Value** | 这次检测最终用了哪个值、来自哪个来源、版本是什么 | CheckList / CheckListItem 运行实例 + 版本化快照 |

现在旧模型把前两者都塞在 `TestItem.ParamRequireDefinitions`，把生产逻辑塞在 `ParamStructure` + `Formula` + `ParamRule`，并且按 `StructureId` / `FormulaId` 查规则。这就是“item 需要的参数该去调用哪个标准下辖的 rule”说不清楚的根源。

## 1.2 TestItem 下面放参数需求，是否正确？

**部分正确，但要拆开、降级为“契约”，不要把具体参数表、默认值、计算规则都挂在 Item 下面。**

### 适合留在 TestItem 的

- 该测试项的**标准输出契约/参数角色**：例如 DIM_001 需要哪些结果槽位、哪些必填、哪些可选、参数类型/含义；
- 该测试项的语义分类、所属测试组、适用范围；
- 可选的适用标准族关系；
- 仅针对该测试项、且**不依赖具体标准方法**的补充参数需求。

### 不适合放在 TestItem 的

- 具体标准/方法下的参数名与计算逻辑（属于 Standard / StandardFamily）；
- 具体数值默认值、限值、买家要求（属于 Buyer 或检测实例）；
- 与某个标准绑定的参数定义（属于 Standard 或绑定关系）；
- 同一参数在不同标准下不同的类型/schema（应该由全局 `ParamDefinition` 统一，方法差异只体现为取值/限值）。

### 推荐调整

- `TestItem` = 测试能力/输出契约：`TestItem` 下有 `TestItemParameterRequirement`（要求哪些参数、必填与否、在什么标准/买家条件下要求）；
- 新增全局 `ParamDefinition` 目录：所有参数的类型、单位、精度、标签、允许值集中定义；
- `ParamStructure` 不再承担“参数定义 + 默认值 + 规则容器”的混合角色，而是：
  - **Producer/Actor**：某个标准/项级/买家范围下，一组规则集如何产出参数；
  - 或者直接由“规则集快照”替代，`ParamStructure` 只保留为配置/编辑视图。

## 1.3 Standard 与 Item 提供/需求的参数不一致，怎么解决

关键是：**不要再按“哪个 Structure / 哪个 Formula 的规则”来找，而是按“参数生产者 + 作用域 + 优先级”来求解。**

### 1.3.1 明确三方职责

- **Standard / StandardFamily**：提供“按该标准方法能计算/判断出来的参数”，以及这些参数依赖的规则；
- **TestItem**：声明“这次测试需要完整交付哪些参数”，以及标准无法覆盖时的**项级补充参数需求**；
- **Buyer**：覆盖/追加该买家特有的参数、限值、方法差异；
- **CheckListItem**：本次实际测试的上下文，选择 TestItem + 一个或多个 Standard（+ Buyer），并固定规则集版本。

### 1.3.2 对“Item 需要但 Standard 不提供”的参数分类

不要把所有缺失参数都当成“该去调某个 standard 的 rule”，先分类：

| 类型 | 例子 | 应该由谁生成 |
|---|---|---|
| **标准方法参数** | 该标准方法定义的计算结果 | Standard 规则 |
| **项级计算补充参数** | 测试项固定需要的额外派生值，跨标准不变 | TestItem Supplement 规则集 |
| **项级默认/常量参数** | 固定默认值、固定描述 | TestItem 需求定义中的默认值/常量补充规则 |
| **买家覆盖参数** | 买家指定限值、替换算法 | Buyer 规则集 |
| **人工/样品输入参数** | 操作员填写的环境条件、样品信息 | CheckListItem 输入需求，不计算 |
| **真正找不到生产者的必填参数** | 配置缺失 | 校验失败并明确报告“缺少生产者”，不要静默补空 |

其中真正“需要计算”的额外参数：

- 如果它是**跨标准通用的测试项语义** → 放 **TestItem 级补充规则集**，宿主在标准层之后调用；
- 如果它其实是**某个标准方法的一部分** → 应该归到该 Standard / StandardFamily，而不是挂 Item 上；
- 如果它是**某买家特有** → 放 Buyer 覆盖层。

### 1.3.3 多个 Standard 同时被选中时

`CheckListItem.StandardIds` 有多个时，不要靠“遍历顺序碰运气”。推荐：

1. 每个 Standard 贡献自己能生产的 `parameterName -> candidate`；
2. 合并规则：
   - 同一参数由多个 Standard 产出时，必须有显式规则：
     - 由 Item-Standard 绑定指定主标准；
     - 或按标准族/标准优先级；
     - 或显式标记冲突（不允许静默覆盖）；
3. Item 所需参数取所有贡献的并集；
4. 仍缺失的交给 Item Supplement 层；
5. 再缺失则交给默认/人工输入要求或报配置错误。

### 1.3.4 规则调用逻辑

不是“针对某个参数去问哪个 standard 的 rule”，而是：

```text
选定 (TestItem, StandardIds, Buyer)
  → 解析生效的参数需求集合（Item Requirement ∪ Standard 贡献 ∪ Buyer 追加）
  → 按作用域执行规则集：
       Standard 层（每个选中标准/标准族）
       TestItem Supplement 层
       Buyer Override 层
  → 每层产出 parameter -> value 候选（带来源/优先级）
  → 按明确优先级合并候选
  → 未满足项：默认值补偿 / 人工输入要求 / 校验失败
```

这样“额外参数集去哪生成”就不需要靠某个标准下辖的匿名 rule 猜，而是由**作用域明确的规则集**回答。

### 1.3.5 优先级建议

建议把“执行顺序”和“取值优先级”分开：

- 执行顺序按依赖：先标准基础参数，再项级补充，再买家覆盖；
- 取值优先级按来源声明：
  `买家显式覆盖 > 标准方法结果 > 项级补充 > 参数定义默认值 > 人工输入`
  （具体哪级最高可以按业务再定，但必须显式、可配置，而不是靠执行顺序覆盖）；
- 每层结果都保留 `source`（standard/itemSupplement/buyer/default）与 `ruleSetVersion`，方便追溯“这个值是谁给的”。

## 1.4 这对后续宿主模型与 Core 对接的意义

Core 完全不用变——它只负责“给定一份快照和条件，算参数”。

宿主侧需要重新设计的是：

1. **参数定义目录**（统一 schema/type/单位/允许值）；
2. **TestItem 输出契约**（需要哪些参数、是否必填、适用条件）；
3. **规则集按作用域发布**：
   - Standard / StandardFamily 规则集；
   - TestItem Supplement 规则集；
   - Buyer 覆盖规则集；
   - 每份快照可独立版本化；
4. **CheckList/CheckListItem 的求值编排器**：
   - 根据选择的标准/买家解析需要的快照列表与顺序；
   - 用现有的 `ParamEngineLayerPlan` 调 Core；
   - 收集各层 candidate 与来源，按优先级合并；
   - 做缺失校验/默认补偿/人工输入提示。

也就是说，之前写的 `ParamEngineHostOrchestrator` 只是“执行层”的适配，真正需要先定的是上面的**配置域模型**，然后适配层才按新模型来组装 LayerPlan。

## 1.5 总体建议

先不急着改代码或继续迁旧规则，建议先产出外层领域模型设计文档，明确：

1. 参数定义/需求/生产/结果四类对象的归属；
2. TestItem、Standard、Buyer、CheckListItem 各自拥有的字段与聚合边界；
3. 多标准合并与缺失参数的分类及处理策略；
4. 规则集的作用域与版本粒度（按 StandardFamily / TestItem / Buyer 还是组合）；
5. CheckListItem 的最终参数契约与守恒规则（怎样才算“完整测试”）。

这份模型定下来之后，再决定：

- `TestItem.ParamRequireDefinitions`、`ParamStructure`、`Formula`、`ParamRule` 哪些保留、哪些废弃；
- 旧规则迁移转换器按什么快照边界组织；
- `ParamEngineHostOrchestrator` 的 LayerPlan 如何从新模型生成。

方向上是：**Core 保持纯净；外层从“以 Structure 为中心的规则容器”演进为“以参数契约 + 生产作用域为中心”的配置模型。** 这样 LIMS 里“Item 要什么、Standard 能算什么、Buyer 覆盖什么、缺少时谁补”才有唯一、可校验、可追溯的答案。

---

# 第二章 可能的设计思路（后续安排）

> 本章是后续设计工作的候选方案与推进路线，用于承接第一章的思考，不等于最终定案；
> 关键决策项会在实施前逐项确认并回写本章或单独 ADR。

## 2.1 设计原则

1. **Core 不变**：Core 继续只做“版本化快照 + 条件字典 → 参数 + Trace”的确定性求值；不在 Core 内引入 TestItem、Standard、Buyer、Layer 等宿主概念。
2. **一个参数只有一个权威定义**：参数的类型、单位、精度、允许值由全局 `ParamDefinition` 统一，任何作用域不得私自定义同名字段的不同类型。
3. **需求与生产分离**：TestItem 只表达“需要什么”，各作用域规则集表达“怎么算出来”，二者通过 `ParameterName` 与作用域绑定关联。
4. **作用域显式、优先级显式**：参数候选必须带来源作用域与版本；合并优先级由配置显式声明，不依赖遍历顺序或静默覆盖。
5. **配置期校验优先于运行期兜底**：缺失生产者、类型不匹配、无优先级的多生产者冲突，应在规则集发布/绑定保存时被校验拒绝。
6. **运行实例可重放**：CheckListItem 保存解析后的求值计划（各作用域快照版本）与来源信息，而不只保存最终 `ParamSet`。

## 2.2 候选聚合与对象模型

### 2.2.1 全局参数目录：`ParamDefinition`

| 字段 | 说明 |
|---|---|
| `ParamName` | 规范参数名（大小写不敏感唯一） |
| `ValueTypeName` / `TypeCode` | 值类型（String / Number / Boolean / Date / List / Object） |
| `Unit` / `Precision` | 单位与精度说明（供展示/校验，不改变 Core 求值） |
| `DisplayName` / `Description` | 展示与说明 |
| `AllowedValues` | 可选：枚举/允许值集合 |
| `Status` | Draft / Active / Deprecated |

- 参数目录是稳定基础数据，由 Standard/TestItem/Buyer 共同引用；
- 后续可扩展为 `ParamDefinitionVersion`，使参数类型变更也有版本。

### 2.2.2 测试项：`TestItem` + `TestItemParameterRequirement`

```text
TestItem（测试能力/输出契约）
 ├─ Id / NameEn / NameChn / Group / Status / IsFeasible
 ├─ ApplicableStandardFamilies（可选：适用标准族）
 ├─ ParameterRequirements: List<TestItemParameterRequirement>
 └─ SupplementRuleSetRef（可选：项级补充规则集引用）
```

`TestItemParameterRequirement` 候选字段：

| 字段 | 说明 |
|---|---|
| `ParamName` | 引用的 `ParamDefinition` 名称 |
| `IsRequired` | 是否必须交付 |
| `Applicability` | 适用条件：任意标准 / 指定 StandardFamily / 指定 Standard / 指定 Buyer 等（初期可只支持标准族过滤） |
| `MissingPolicy` | 缺失策略：`RequireInput` / `UseSupplementRule` / `UseDefault` / `FailValidation` |
| `DefaultValue` | 常量默认值（仅 `UseDefault` 时） |
| `SourcePreference` | 可选：多标准冲突时首选生产作用域（如指定 StandardId/StandardFamilyId） |

> 说明：需求只引用参数名与策略，不内嵌规则表达式、不复制参数 schema。
> 若一期不想引入 `Applicability` 的复杂结构，可先支持“无条件必填/可选 + 缺失策略”，保留扩展位。

### 2.2.3 标准与标准族：`Standard` / `StandardFamily` + 生产声明

```text
StandardFamily（可选分组，承载共同方法族逻辑）
 ├─ FamilyId / Code / Name / Status
 └─ RuleSetRef（标准族级规则集引用）
 
Standard（具体测试方法）
 ├─ StandardId / Name / Status
 ├─ FamilyId?
 ├─ ProvidedParameters: List<StandardParameterContribution>
 └─ RuleSetRef（标准级规则集引用）
```

`StandardParameterContribution` 候选字段：

| 字段 | 说明 |
|---|---|
| `ParamName` | 该标准可产出的参数（引用 `ParamDefinition`） |
| `IsDefaultProducer` | 多标准同时选中时是否默认主生产者 |
| `Priority` | 同参数多生产者竞争时的默认优先级（可选） |
| `RequiredInputs`（可选） | 声明依赖的输入条件/参数，供拓扑排序与配置校验 |

- 具体方法逻辑仍由 `RuleSetSnapshot` 承载（规则集由现有 Core AST 表达）；
- `Standard` / `StandardFamily` 只负责“声明作用域 + 关联规则集版本 + 声明产出”，不重复保存参数 schema。

### 2.2.4 买家：`Buyer` 覆盖

```text
Buyer
 ├─ BuyerId / Code / Name / Status
 └─ Overrides: List<BuyerOverrideRuleSetRef>
       ├─ Scope: Buyer × (可选 TestItem/StandardFamily)
       ├─ RuleSetVersionRef
       └─ TargetParameters（可选声明）
```

- Buyer 覆盖包含参数取值规则、限值、允许值/展示的覆盖；
- 优先级默认最高（显式覆盖），但具体是否允许覆盖某参数可由配置/绑定约束（例如某些标准结果不允许买家改写）。

### 2.2.5 绑定关系：`TestItemStandardBinding`（可选但推荐）

用于显式回答“这个 Item 在这个 Standard 下需要哪些额外参数、由谁生成”：

```text
TestItemStandardBinding
 ├─ TestItemId
 ├─ StandardId 或 StandardFamilyId
 ├─ ExtraParameterRequirements（该组合下追加的参数需求）
 ├─ SupplementRuleSetRef（该组合下的项级/绑定级补充规则集）
 ├─ ProducerPreference（冲突时的主生产者/优先级）
 └─ Status / EffectiveDate
```

- 若大部分额外参数与标准无关，可只放在 `TestItem.SupplementRuleSetRef`；
- 若某些额外参数依赖“特定 Item + 特定标准”组合，则放绑定级；
- 绑定关系是配置校验的核心对象：保存绑定即可计算“生效参数契约”。

### 2.2.6 规则集发布：`RuleSetPublication`（扩展现有 `rule_set_versions`）

在现有 `RuleSetSnapshot` 之外补充宿主作用域元数据：

| 字段 | 说明 |
|---|---|
| `ScopeType` | `Global` / `StandardFamily` / `Standard` / `TestItem` / `Buyer` / `TestItemStandardBinding` |
| `ScopeKey` | 作用域实体 Id/Code（Global 为空） |
| `Version` | 快照版本（不可变） |
| `SchemaVersion` | 表达式 AST 版本（沿用 `"1.0"`） |
| `Status` | Draft / Published / Active / Archived |
| `PublishedAt` / `PublishedBy` | 审计字段 |

> 规则集内容仍为 Core 的 `RuleSetSnapshot`；`RuleSetValidator` 先在 Core 做表达式结构校验，宿主再叠加“参数契约校验”（见 2.4）。

### 2.2.7 检测单与检测项运行实例：`CheckList` / `CheckListItem`

```text
CheckListItem（运行实例）
 ├─ TestItemId
 ├─ StandardIds（本次选中的标准）
 ├─ BuyerCode / IsIndividualTraveler（来自检测单/订单上下文）
 ├─ EffectiveRequirementSnapshot（冻结后的生效参数需求契约）
 ├─ EvaluationPlanSnapshot（按顺序的层与快照版本列表）
 ├─ InputRequirements（需要人工/样品输入的参数）
 ├─ ParamSet（最终结果）
 └─ ParameterSources / Traces（来源与规则命中轨迹）
```

- `EvaluationPlanSnapshot` 示例：

```text
[
  { LayerName: "Standard:STD-001", ScopeType: "Standard", ScopeKey: "STD-001", RuleSetVersion: "std-2026.1" },
  { LayerName: "ItemSupplement:DIM_001", ScopeType: "TestItem", ScopeKey: "DIM_001", RuleSetVersion: "item-2026.1" },
  { LayerName: "Buyer:Mango", ScopeType: "Buyer", ScopeKey: "MANGO", RuleSetVersion: "buyer-2026.1" }
]
```

该计划可直接映射为宿主现有的 `ParamEngineLayerPlan[]` 调用 Core；无需 Core 理解层语义。

### 2.2.8 参数候选与合并结果：`ParameterCandidate` / `ParameterResolution`

```text
ParameterCandidate
 ├─ ParamName
 ├─ Value
 ├─ SourceScopeType / SourceScopeKey
 ├─ RuleSetVersion
 ├─ RuleId?（若可追溯）
 └─ LayerIndex / Priority

ParameterResolution
 ├─ ParamName
 ├─ SelectedCandidate（按优先级选中的候选）
 ├─ Alternates（其余候选，供审计/冲突展示）
 ├─ ResolutionType：Rule / Supplement / BuyerOverride / Default / ManualInput / Missing
 └─ Warning/Conflict（多候选且无显式优先级时）
```

- 宿主编排器分两层职责：
  1. **执行层**：按 `EvaluationPlanSnapshot` 依次调 Core，把当前已生成参数按需回流到条件池（现有 `ParamEngineHostOrchestrator` 可继续承担）；
  2. **解析层**：收集各层候选人，按显式优先级合并为最终 `ParamSet`，并输出缺失/冲突清单。

## 2.3 求值编排与合并算法（候选）

### 2.3.1 配置期：解析生效契约

输入：`(TestItem, StandardIds, BuyerCode)`。

1. 收集 `TestItem.ParameterRequirements`（按 `Applicability` 过滤）；
2. 收集选中 Standard/StandardFamily 的 `ProvidedParameters`（作为“可生产”声明，不等同于最终必填）；
3. 收集 Buyer 覆盖目标/追加需求；
4. 合并为 `EffectiveRequirementSnapshot`：
   - 每个参数记录：是否必填、来源约束、缺失策略、默认值、允许生产者集合；
   - 多标准都声明能生产同一参数时，按 `SourcePreference` / `IsDefaultProducer` / 显式优先级确定顺序；无法确定时在配置期报冲突；
5. 校验每个必填参数至少存在一个可选生产路径（Standard / Supplement / 默认 / 人工输入），否则配置期失败并输出参数级错误清单。

### 2.3.2 运行期：分层执行

候选执行顺序（按依赖方向）：

1. **Standard 层**（每个选中标准/标准族，按优先级）；
2. **Item Supplement 层**（项级/绑定级补充规则集）；
3. **Buyer Override 层**（买家覆盖规则集）；
4. **补偿/默认层**（宿主侧默认值填充，不进入 Core 规则快照）；
5. **校验层**（必填、类型、允许值、人工输入检查）。

若某层声明依赖另一个层的产出（例如 Standard 规则依赖 Item 补充参数），应在配置期通过 `RequiredInputs` 构建依赖图并拓扑排序；无法消解的循环依赖在配置期报错。

### 2.3.3 合并优先级与冲突策略

推荐显式默认优先级（可按业务调整并写入配置）：

```text
BuyerOverride > Standard > ItemSupplement > Default > ManualInput
```

规则：

- 同优先级多候选 → 若未显式声明 resolves，产生 `Conflict` 校验告警/错误；
- 每层仍保留候选原始值，最终写入 ParamSet 的值附带来源与 `ruleSetVersion`；
- Core 内部“同一快照内多规则写同一参数后写覆盖”的行为不变，但宿主应尽量让一个参数在一个作用域快照内只有一个权威生产规则；跨作用域覆盖由解析层完成。

### 2.3.4 缺失参数处理

| 情况 | 处理 |
|---|---|
| 有默认值且策略允许 | 默认层补值，记录 `ResolutionType = Default` |
| 需要人工/样品输入 | 写入 `InputRequirements`，前端/人工填写后重新触发计算或校验 |
| 需要补充规则但规则未配置 | 配置校验阶段报错；运行时返回缺失清单 |
| 必填且无任何生产路径 | 运行失败/校验失败，返回结构化缺失参数列表，不静默写空 |

## 2.4 配置期校验规则（宿主侧，叠加在 Core 校验之上）

在保存/发布参数需求、标准贡献、绑定或规则集快照时校验：

1. 引用的 `ParamName` 必须存在于 `ParamDefinition` 且为 Active；
2. 规则动作 `TargetParameter` 必须落在该规则集作用域的“可生产参数”声明范围内（防止标准规则偷偷写别的域的参数）；
3. TestItem 必填参数的每个需求都有生产路径（Standard/Supplement/Default/ManualInput）或明确失败策略；
4. 同参数多生产者的优先级/冲突规则可解析；
5. 参数类型与 `ParamDefinition` 一致；
6. 表达式结构使用 Core `RuleSetValidator` 校验（函数白名单、变量作用域、深度/节点限制等）；
7. 绑定有效期/状态与引用快照状态一致（不能引用未发布/已归档版本）。

> 这些校验属于宿主 Application 层，不进入 Core；Core 只提供规则集内部的静态校验能力。

## 2.5 数据与存储侧建议（演进方向）

在现有 `param_engine` schema 基础上，后续可逐步新增或扩展：

| 表/对象 | 用途 |
|---|---|
| `param_definitions` | 全局参数目录 |
| `test_item_parameter_requirements` | TestItem 参数需求契约 |
| `standard_parameter_contributions` | Standard/StandardFamily 可生产参数声明 |
| `buyer_parameter_overrides` / `buyer_rule_set_refs` | 买家覆盖与追加 |
| `test_item_standard_bindings` | Item × Standard 组合的补充/优先级配置（可选） |
| `rule_set_versions` 扩展 | `scope_type` / `scope_key` / `status` / 发布时间与操作人 |
| `checklist_evaluation_plans`（或存于 CheckListItem JSON） | 检测项冻结的生效契约与分层快照版本 |
| `parameter_resolution_log`（可选） | 参数来源/候选/冲突/版本审计 |

> 具体表结构在模型确认后按 AGENTS 约定先更新 `database/schema-v1.sql` 与 `docs/03-database-schema.md`，再实现 Infrastructure 映射。

## 2.6 分阶段推进建议

### 阶段 A：模型确认（文档阶段）
- 确认第二章的聚合归属、优先级默认值、绑定粒度、作用域版本粒度；
- 输出最终版外层领域模型文档（或拆分 ADR）。

### 阶段 B：宿主领域模型与校验（不切旧运行链路）
- 在 NX-lims 宿主侧引入新模型/契约对象与配置期校验器；
- `ParamEngineHostOrchestrator` 仍保留为执行适配层，接口不急着改；
- 新模型与旧模型之间先做只读兼容/映射测试。

### 阶段 C：旧配置迁移与快照发布
- 旧 `TestItem.ParamRequireDefinitions` → 新 `TestItemParameterRequirement`（按业务确认缺失策略）；
- 旧 `ParamStructure / Formula / ParamRule` → 按作用域拆分并转换为 `RuleSetSnapshot`（需先补 `ConditionPattern` 转换器与差分用例）；
- 旧 Buyer 限值/覆盖 → 新 Buyer 覆盖层；
- 发布首批按作用域版本化的快照。

### 阶段 D：编排切换与影子运行
- 由新模型生成 `EvaluationPlanSnapshot` → `ParamEngineLayerPlan[]` 调 Core；
- 新旧引擎并行双跑，记录参数来源/差异；
- 差异清零后切换调用点，保留回退开关，最后清理旧代码。

## 2.7 尚待讨论的决策点

1. `TestItemParameterRequirement` 是否只按参数名引用，还是引入“抽象角色”再映射到参数名？（建议一期直接按参数名，避免间接层）
2. `TestItemStandardBinding` 是独立配置聚合，还是由 `(TestItem, StandardIds)` 动态推导？哪些额外参数必须绑定到组合级？
3. 默认合并优先级是否采用 `BuyerOverride > Standard > ItemSupplement > Default > ManualInput`？
4. 多标准同时选中时，冲突默认是“配置期报错”还是允许显式优先级/主标准？
5. 规则集作用域应按 `StandardFamily`、`Standard`、`TestItem`、`Buyer` 哪些维度发布？是否需要组合作用域（如 Buyer × TestItem）？
6. `ParamStructure` 在新模型中保留为编辑视图/编译产物，还是彻底由“作用域规则集”替代？
7. 人工/样品输入参数由 `CheckListItem` 输入需求承载，还是归还给宿主业务流程（ConditionPool 的初始输入）？
8. 参数来源与解析日志的持久化粒度（仅存最终 `ParamSet` + 计划版本，还是保存候选/冲突明细）？

## 2.8 已确认决策与当前阶段

以下决策已确认，后续设计以此为准：

1. **新宿主落点与组织形式**：采用模块化单体 + 绞杀者迁移；在仓库根新建独立顶层目录 `ODM-NX Host/`，包含独立解决方案 `OdmNx.Host.sln` 与 `Domain / Application / Infrastructure / Integration` 四个项目及对应测试工程；现有 Web 宿主作为组合根逐步引用，不新建独立 Web 服务，也不把新模型塞进旧 `src/`。
2. **并行模型**：新模型与旧 `TestItem / Standard / Buyer / ParamStructure / ParamRule` 并行存在，旧模型保留，逐步迁移切换。
3. **独立新数据库**：新宿主与 ODM-NX Core 的运行使用新数据库，不与旧宿主库混用，不使用跨旧库外键。
4. **先聚合后 SQL**：先完成宿主聚合根与领域模型设计并评审通过，再通过 SQL 建表并同步 Infrastructure 映射。
5. **复杂买家与影子验证**：现有线上简单的买家及其逻辑保留不动；新架构用于实现更复杂的买家，同时以旧买家逻辑作为影子验证（Shadow / Dual-run）对照基线，差异需可追溯、可解释。

当前阶段：已完成 `ODM-NX Host/` 文件结构与可编译项目骨架（暂未编写聚合实现与数据库映射），下一步开始宿主聚合根设计。

## 2.9 模型定位与逐项重构思路

> 本节整理对候选模型定位的进一步讨论，后续业务举例将按这里的定位逐项验证。

### 2.9.1 三句话定位校准

| 初步理解 | 精确表述 |
|---|---|
| 有一个模型保存所有参数定义，相当于参数总表，其他聚合根只能引用 | 对，即 **`ParamDefinition` 全局参数目录**。它只放“参数是什么”（名称、类型、单位、精度、允许值、展示等），**不放某个标准/测试项/买家专属的默认值、限值、计算规则**。 |
| `TestItemParameterRequirement` 维护 item 级别的参数需求定义 | 基本对，但它是 **需求契约**，不是参数定义。它引用 `ParamDefinition`，说明“这个测试项需要哪些参数、是否必填、在什么条件下需要、缺失时怎么处理、默认由哪个作用域生产”；同一参数的类型不能在这里重新定义。 |
| `StandardParameterContribution` 规定当前 standard 层会产生怎样的参数 | 对，但补充：它声明的是 **Standard 作用域对参数的贡献/可生产集合**（可含默认生产者、优先级、依赖输入），**具体怎么算由该作用域发布的规则集快照实现**；贡献声明和规则集之间会做一致性校验。 |

一句话关系：

> `ParamDefinition` 定义“**是什么**”；  
> `TestItemParameterRequirement` 定义“**要什么**”；  
> `StandardParameterContribution` / Supplement / BuyerOverride 定义“**谁能产、从哪来、谁优先**”；  
> `RuleSetPublication`（作用域规则集快照）定义“**怎么算**”；  
> `CheckList` 运行实例保存“**这次实际用了哪个值、哪个版本、为什么**”。

### 2.9.2 `ParamDefinition`：全局参数总表（唯一权威定义）

**解决的问题**：旧架构中同一参数可能在多处重复定义，且可能不一致：

- `TestItem.ParamRequireDefinitions` 中 `ParamRequireDefinition` 有 `ParamName` + `ParamTypeName`；
- `ParamStructure.Schema.RequiredParam` 中 `ParamDefinition` 也有 `Name` + `ValueTypeName`；
- `ParamSchema.ConditionRequirements` 中又有字段名；
- `ParamRule` 又通过 `ParamName` 写结果。

同一参数名在 Item 下定义一次类型、在 Structure 下再定义一次、规则里再写一次字符串；类型或含义变更时无法保证一致，也无法说清 Item 下的 `ParamTypeName` 到底是“需求类型”还是“运行时定义”。

**新模型**：

```text
ParamDefinition
  ParamName（唯一，大小写不敏感）
  TypeCode / ValueTypeName
  Unit / Precision
  DisplayName / Description
  AllowedValues?
  Status（Active / Deprecated）
```

- 其他聚合根只能引用 `ParamName`（或参数 Id）；
- 所有引用该参数的规则、需求、贡献共享同一个类型/单位规范；
- 参数改名/废弃通过版本或 deprecation 流程，不允许各处私自改；
- **默认值不放在这里**：默认值往往依赖标准、测试项或买家，属于上下文策略。

**待确认点**：是否所有内部中间参数都进入总表？初步建议：对外交付/报告/上下文可引用的参数必须进总表；纯规则内部中间值优先用 `let` 变量，不污染总表；如确需跨规则共享中间参数，再登记为内部参数。

### 2.9.3 `TestItemParameterRequirement`：测试项的输出需求契约

**解决的问题**：旧 `ParamRequireDefinition` 把“参数类型 + 默认值 + 适用标准类型 + 必填性”混在一起：

- `ParamTypeName` 与结构定义重复；
- `UniversalDefault` / `StandardDefaults` 用 `StandardType` 枚举做 key，粒度较粗（如 `ISO`、`AATCC`），不能精确表达具体 Standard/StandardFamily/买家；
- `IsApplicableTo(StandardType)` 决定参数是否适用，但实际需求可能依赖标准、买家、检测类型等多个条件。

**新模型**：

```text
TestItem
  └─ ParameterRequirements: List<TestItemParameterRequirement>

TestItemParameterRequirement
  ParamName                → 引用 ParamDefinition
  IsRequired               → 是否必须交付
  Applicability?           → 任意标准 / 标准族 / 指定 Standard / 买家等
  MissingPolicy            → RequireInput / UseSupplementRule / UseDefault / FailValidation
  DefaultValue?            → 仅 UseDefault 时的常量默认值
  SourcePreference?        → 多标准都可生产时的首选生产作用域
```

它回答：要不要这个参数？必填还是可选？在什么条件下要？缺了怎么办？优先从哪个标准/补充作用域取？

它不回答：参数类型是什么（总表）、规则怎么算（规则集）。

### 2.9.4 `StandardParameterContribution`：Standard 作用域的“产出声明”

**解决的问题**：旧架构没有显式的“Standard 能生产哪些参数”声明，规则只挂在 `Formula` / `ParamStructure` 下：

- 判断参数该由哪个标准负责只能按 `StructureId` 反查；
- 规则可以写任意 `ParamName`，没人校验是否属于该标准职责；
- 多标准可能产出同名参数时没有声明谁优先；
- Item 需要的额外参数找不到生产者时，只能遍历 Structure 名碰运气或静默缺失。

**新模型**：

```text
Standard / StandardFamily
  └─ ProvidedParameters: List<StandardParameterContribution>

StandardParameterContribution
  ParamName             → 引用 ParamDefinition
  IsDefaultProducer?    → 多标准同时选中时是否默认主生产者
  Priority?             → 同参数多生产者竞争时的默认优先级
  RequiredInputs?       → 该参数依赖的输入条件/参数（供依赖排序与校验）
```

定位是**声明 + 索引，不是规则本身**：

- 声明“我这个标准/标准族能产出哪些参数”；
- 关联该作用域发布的 `RuleSetPublication`；
- 配置期校验：规则集中所有 `AssignAction.TargetParameter` 必须落在该作用域声明的可生产参数集合（或显式允许的内部参数）内，否则发布拒绝；
- 运行期 Core 不需要知道 Standard，宿主按作用域取快照并组装 LayerPlan。

### 2.9.5 `TestItemStandardBinding`

有些需求/补充只对“某个 Item + 某个 Standard 的组合”成立：

- 同一 TestItem 在 Standard A 下需要额外参数 X，在 Standard B 下不需要；
- Item 与 Standard 组合下需要指定某参数的主生产者；
- 某组合有专属补充规则集。

```text
TestItemStandardBinding
  TestItemId
  StandardId / StandardFamilyId
  ExtraParameterRequirements
  SupplementRuleSetRef
  ProducerPreference / Priority
  Status / EffectiveDate
```

避免把组合级差异硬塞给 Item 或 Standard。

### 2.9.6 `Buyer` 覆盖模型

旧架构中买家逻辑是：

- `ParamGenerationUseCaseService` 先跑 buyer 关联公式对应的结构，再跑标准层补齐缺失参数；
- 优先级写死在 Coordinator/UseCase 执行顺序里，不是显式配置；
- 买家关联关系分散在 `Formula.BuyerIds` / `ParamStructure.BuyerIds` / `formula_buyer` 等表中。

新模型：

```text
Buyer
  └─ Overrides / RuleSetRefs:
       Scope（Buyer × 可选 TestItem/StandardFamily）
       RuleSetVersionRef
       TargetParameters 声明
```

- 买家覆盖是独立作用域规则集；
- 覆盖哪些参数、优先级是什么、哪些参数允许买家覆盖，都是显式配置；
- 现有线上简单买家逻辑保留，新架构实现复杂买家，同时以旧买家逻辑作为影子验证基线，双跑对比参数与命中差异。

### 2.9.7 `RuleSetPublication`：按作用域发布规则集快照

这是 Core `RuleSetSnapshot` 与宿主配置之间的桥：

```text
RuleSetPublication
  ScopeType: Global / StandardFamily / Standard / TestItem / Buyer / TestItemStandardBinding
  ScopeKey
  Version（不可变）
  SchemaVersion（Core AST 版本，当前 "1.0"）
  Status: Draft / Published / Active / Archived
  Snapshot: RuleSetSnapshot（Core 规则集）
```

每份快照独立版本化；运行实例持久化版本信息，保证可重放。

### 2.9.8 `CheckListItem` 运行实例与 `EvaluationPlan`

```text
CheckListItem
  TestItemId
  StandardIds
  BuyerCode / IsIndividualTraveler
  EffectiveRequirementSnapshot   ← 本次冻结的需求契约
  EvaluationPlanSnapshot         ← 有序 LayerPlan（各作用域 + 快照版本）
  InputRequirements              ← 需要人工/样品输入的参数
  ParamSet                       ← 最终结果
  ParameterSources / Traces      ← 参数来源、规则命中、冲突/警告
```

`EvaluationPlanSnapshot` 示例：

```text
[
  Standard:STD-001  → RuleSetVersion "std-2026.1"
  TestItem:DIM_001  → RuleSetVersion "item-supp-2026.1"
  Buyer:Mango       → RuleSetVersion "buyer-mango-2026.1"
]
```

直接映射为已有 `ParamEngineLayerPlan[]` 调用 Core，Core 不需要知道“层”。

### 2.9.9 `ParameterCandidate` / `ParameterResolution`

每层调 Core 返回 `parameters` 字典；宿主在执行层之上再做解析层：

```text
ParameterCandidate
  ParamName, Value, SourceScopeType, SourceScopeKey, RuleSetVersion, RuleId?, Priority

ParameterResolution
  ParamName, SelectedCandidate, Alternates, ResolutionType, Conflict/Warnings
```

- 执行顺序按依赖；
- 取值优先级显式配置（候选默认建议：`BuyerOverride > Standard > ItemSupplement > Default > ManualInput`）；
- 多候选冲突无显式优先级时在配置期报错/告警，避免静默覆盖。

## 2.10 与旧架构的关键不同点

| 维度 | 旧架构 | 新架构 |
|---|---|---|
| 参数定义 | `ParamRequireDefinition.ParamTypeName`、`ParamStructure.Schema.RequiredParam`、`ParamRule.ParamName` 多处定义/引用 | 统一 `ParamDefinition` 目录，其他模型只引用 |
| Item 需求 | `TestItem.ParamRequireDefinitions` 混合类型、默认值、标准类型适用 | `TestItemParameterRequirement` 只表达需求与缺失策略，引用总表 |
| 标准产出 | 无显式声明，靠 `Formula`/`ParamStructure` 反查规则 | `StandardParameterContribution` 显式声明，规则发布校验一致性 |
| 生产方式 | 规则挂在 `Formula`/`Structure` 下；按 `StructureId`/`FormulaId` 加载 | 按作用域发布 `RuleSetPublication`；规则集是版本化快照 |
| 额外参数 | Item 需要但标准不提供时，无明确归属，靠 Structure 匹配或缺失 | 分类为 Standard / Item Supplement / Default / Buyer / ManualInput，各有归属 |
| 多标准冲突 | `foreach standard` 合并 ParamSet，后写覆盖，顺序敏感 | StandardContribution + Binding 优先/默认生产者；无解在配置期报错 |
| 买家覆盖 | 代码中先 buyer 层再 standard 层补齐，硬编码优先级 | 显式 Buyer 作用域规则集 + 候选优先级，支持旧买家影子验证 |
| 规则查找 | 按 StructureId/FormulaId 查规则 | 按作用域 + 版本加载快照 |
| 结果来源 | 只有一个 ParamSet，覆盖无痕迹 | 保留候选来源、快照版本、规则 Trace |
| 配置校验 | 主要在领域激活时做简单非空/类型检查 | 参数契约校验 + 作用域目标校验 + Core `RuleSetValidator` |

## 2.11 实际例子对照

### 例 1：同一参数类型定义漂移

旧架构里 `TestItem.ParamRequireDefinition` 写 `ParamTypeName = "System.Decimal"`，`ParamStructure.Schema.RequiredParam` 写 `System.String`，规则却按字符串比较。

新架构：`ParamDefinition.WashingTemperature` 只定义一次类型 `Number`；TestItem 需求、Standard 贡献、规则动作全部引用；配置发布时校验目标类型与总表一致，冲突当场拒绝。

### 例 2：Item 需要额外参数，Standard 不产出

`DIM_001` 需要 `ShrinkageResult`，某标准只产出 `ShrinkageRate`。

旧架构：遍历标准内 `sortedParamStructures`，只执行 `structure.ParamName` 命中缺失集合的结构；没有对应结构就永远缺失；若另一个公式下有同名字段还可能误调用。

新架构按分类处理：

- 标准方法本身定义 → 放进该 Standard 贡献和规则集；
- 所有标准下 DIM_001 都需要、跨标准不变的派生值 → 放 `TestItem` 的 Supplement 规则集；
- 固定默认值 → `TestItemParameterRequirement` 的 `UseDefault`；
- 必须人工填 → `InputRequirements`；
- 找不到任何生产者 → 配置校验失败，报“缺少生产者”。

### 例 3：两个标准都产出同名参数

`ISO 105-C06` 和 `AATCC 61` 都声明产出 `ColorFastnessGrade`：

- 两个 Standard 各自声明 `StandardParameterContribution`；
- `TestItemStandardBinding` 或 `TestItemParameterRequirement.SourcePreference` 指定主生产者或优先级；
- 未指定时配置期报“多生产者冲突”，不允许静默覆盖；
- 旧架构按 `StandardIds` 遍历顺序后写覆盖。

### 例 4：买家覆盖与影子验证

线上简单买家 Mango 的逻辑：`ParamGenerationUseCaseService` 中 buyer 公式结构先执行，再标准结构补齐，覆盖效果隐含在代码执行顺序里。

新架构：把 Mango 表达为 `Buyer` 作用域覆盖规则集；明确配置 TargetParameters 与优先级；新复杂买家走同样机制；双跑时同一 CheckListItem 同时跑旧买家链路与新买家链路，比较 `ParamSet` 和来源 Trace，差异可解释、可追溯。

### 例 5：默认值的粒度

旧架构 `ParamRequireDefinition.StandardDefaults` 用 `StandardType` 枚举做 key（如 `"ISO"`、`"AATCC"`），粒度按大标准类型。

新架构：全局 `ParamDefinition` 不存默认值；默认值可出现在：

- `TestItemParameterRequirement.UseDefault`（item 级通用默认）；
- `TestItemStandardBinding`（item + standard 组合级默认）；
- Standard/Supplement 规则集中的 `AssignAction.DefaultValue`；
- Buyer 覆盖层；

谁更具体、谁优先由候选优先级决定，不再用一个大枚举强行承载。

## 2.12 业务例子检验问题清单

后续业务举例时，用以下四个问题验证新设计是否成立：

1. **这个参数的唯一 schema 定义在哪里？**（期望回答：`ParamDefinition`）
2. **谁要求它？在什么条件下要求？缺失怎么办？**（期望回答：`TestItemParameterRequirement` 或绑定）
3. **谁负责产出它？用哪份规则集哪个版本？**（期望回答：Standard / Supplement / Buyer 作用域 + `RuleSetPublication`）
4. **多个来源都给值时谁赢？为什么？**（期望回答：显式优先级/绑定声明；无解则配置期报错）

如果某个业务例子在这四问上答不出唯一答案，说明模型仍需调整，需要回写本章或补充 ADR。

## 2.13 案例二：Pilling 预洗处理与条件化需求（模型补强）

> 本节整理真实业务案例讨论：以 Pilling resistance（ISO 12945-1 / ISO 12945-2）在某些买家要求预洗处理时的参数生成与调度为例，检验并补强外层模型。
> 结论：**通过补强“条件化需求组 + 能力/提供者解析 + 依赖驱动动态计划”可以实现优雅落地，Core 完全不需要改。**

### 2.13.1 业务场景拆解

以“Pilling resistance（ISO 12945-1/2）+ 某些买家要求预洗处理”为例：

- Pilling 标准本身不提供洗涤说明参数；
- 某些买家要求做一次预洗处理，洗涤次数可能来自买家 manual，也可能每单指定；
- 此时 Item 级参数需要增加洗涤说明中的一系列字段；
- 这些字段由买家要求的洗涤方式对应标准提供，例如 ISO 6330、AATCC 135/150，或者 Miele 机（无特定标准，仅因机型差异需要从现有洗涤说明转换）；
- 字段生成不完全依赖标准层，可能还有买家 manual 对某几个洗涤字段的自定义逻辑；
- 买家 manual 还可以配置条件：什么情况下需要洗涤、什么情况下只需 original sample、什么情况下 original 与 washed sample 一起测试，导致每次需要提供的 parameter 都不一样。

#### 用四问拆解

1. **本次需要哪些参数？** 由买家 manual 与订单条件决定：
   - 基础结果：`PillingGrade_Original`
   - 若需预洗：`PillingGrade_Washed`（或 `BeforeWashPillingGrade` / `AfterWashPillingGrade`）
   - 洗涤说明字段：洗涤程序、温度、次数、洗涤剂、装载量、干燥方式、机器型号等
   - 订单指定：`WashCycles`、`SampleMode`（仅原样 / 原样+洗后样）
   - 参数需求是**条件激活的集合**，而非固定清单。
2. **这些参数的定义在哪？** 全部在 `ParamDefinition` 全局目录（类型、单位、精度、允许值），例如：

```text
PillingGrade_Original   Number / Grade
PillingGrade_Washed     Number / Grade
WashTemperature         Number / ℃
WashCycles              Integer
WashProcedure           String
DryingMethod            String
...
```

无论来自 ISO 12945、ISO 6330、AATCC 135/150、Miele 还是买家 manual，都引用同一份定义。

3. **谁要求这些参数？** 需要**需求组 + 激活条件**：
   - 基础组（始终激活）：Pilling 方法结果参数；
   - 预洗组（`WashRequired == true` 时激活）：洗涤说明字段 + 洗后样参数；
   - 样品模式组（由 `SampleMode` 决定）：`OriginalOnly` 只要原样等级；`OriginalAndWashed` 要原样 + 洗后样等级；
   - 订单级输入：如 `WashCycles` 可由订单显式指定。
4. **谁生产这些参数？**

| 参数 | 生产作用域 | 说明 |
|---|---|---|
| `PillingGrade_Original` | Pilling 测试标准（ISO 12945-1/2） | 主测试方法 |
| `PillingGrade_Washed` | Pilling 测试标准（依赖洗后样） | 依赖预洗结果/状态 |
| 洗涤说明字段 | 洗涤方式标准（ISO 6330 / AATCC 135/150） | 有标准可依 |
| 洗涤说明字段（Miele 机） | **ProcedureProfile / 设备配置作用域**（无对应标准） | 从机型/现有洗涤说明转换而来 |
| 部分洗涤字段的定制逻辑 | **BuyerManual 覆盖作用域** | 买家 manual 自定义逻辑 |
| `WashCycles` 等每单指定值 | **Order/CheckList 输入** | 运行期输入，不是规则计算 |

该例中出现了：主方法标准 + 辅助准备标准 + 设备配置 + 买家 Manual + 订单输入五类来源，且存在依赖与覆盖关系。

### 2.13.2 当前候选模型的四个不足

1. **静态需求不够**：`TestItemParameterRequirement` 只有静态需求，没有条件化需求组，无法表达“满足条件才需要洗涤字段”“某些条件下只需 original sample”。
2. **固定 LayerPlan 不够**：当前 `LayerPlan` 是调用方给的有序固定列表；本例中计划要根据 buyer manual / 订单条件动态生成，且标准之间、标准与设备配置之间存在依赖，不能写死顺序。
3. **缺少准备/辅助作用域与能力提供者概念**：只有 `StandardParameterContribution`；Pilling 是主测试标准，ISO 6330/AATCC 135 是预洗方法标准，Miele 是设备配置；需要统一的“提供某类能力/参数集合”的声明与选择机制。
4. **全局优先级一刀切不够**：例如 `WashCycles` 订单指定值应高于 buyer manual，高于 wash 标准默认值；但另一买家 manual 自定义字段可能又应覆盖标准默认；需要按参数可配置的来源优先级。

### 2.13.3 模型补强方案

#### 3.1 条件化需求：`RequirementGroup` + `RequirementPolicy`

```text
TestItem
  ├─ RequirementGroups:
  │   ├─ BasePillingRequirements（始终激活）
  │   ├─ PreWashRequirements（activation: RequiresPreWash == true）
  │   ├─ OriginalAndWashedRequirements（activation: SampleMode == OriginalAndWashed）
  │   └─ WashManualInputRequirements
  └─ RequirementPolicies: 规则集引用（产出控制输出）
```

`RequirementGroup`：

```text
RequirementGroup
  GroupKey
  ActivationCondition      ← 可复用 Core 条件表达式 AST（或声明式条件）
  Requirements: List<TestItemParameterRequirement>
  RequirementRole?         ← 例如 Result / Preparation / Input
```

**控制输出（Control Outputs）**：复用现有 Core 规则集快照评估条件，但输出到控制命名空间（例如 `__policy.WashRequired`、`__policy.SampleMode`、`__policy.WashProvider`），不是测试结果参数。宿主解释控制输出以激活需求组 / 选择提供者。这样复用 Core 的 AST、函数、三值逻辑与校验器，不引入新表达式语言。

示例：

- 条件 `BuyerCode == "X" AND Order.WashRequired == true` → 输出 `SampleMode = "OriginalAndWashed"`
- 条件 `BuyerCode == "X" AND Order.WashCycles != null` → 输出 `WashCycles = Order.WashCycles`

#### 3.2 作用域角色与能力提供者：`ScopeRole` / `CapabilityProvider`

```text
Standard / StandardFamily / ProcedureProfile
  ├─ ScopeRole: TestMethod | Preparation | EquipmentProfile | BuyerManual | ...
  ├─ ProvidedCapabilities: [PreWashProcedure]
  ├─ ProvidedParameters: [StandardParameterContribution...]
  └─ RuleSetRef / RuleSetPublication
```

| 作用域 | ScopeRole | ProvidedCapabilities | ProvidedParameters |
|---|---|---|---|
| ISO 12945-2 | TestMethod | PillingTest | PillingGrade_Original / _Washed |
| ISO 6330 | Preparation | PreWashProcedure | WashTemperature / WashCycles / DryingMethod... |
| AATCC 135/150 | Preparation | PreWashProcedure | AATCC 洗涤字段 |
| MieleProfile（设备配置） | EquipmentProfile / ProcedureProfile | PreWashProcedure | 转换后的洗涤说明字段 |
| BuyerManual(Mango) | BuyerManual | PreWashProcedure? / Overrides | 覆盖字段与定制逻辑 |

“该调用哪个 standard 下辖的 rule”转化为：**需求槽位 `PreWashProcedure` 选择一个提供者**，候选为 ISO 6330 / AATCC 135 / MieleProfile，按显式规则选择：

- 订单/检测单显式指定的优先；
- 否则 Buyer manual 规则选出；
- 否则 TestItemStandardBinding 指定；
- 都没有则配置期/运行期报“缺少 PreWashProcedure 提供者”。

#### 3.3 动态计划解析器：`EvaluationPlanResolver`

放在宿主 Application / Orchestration 层（不进聚合实体、不进 Core）：

```text
输入：
  TestItem + PrimaryStandardIds + BuyerCode + Order/CheckList 输入条件

步骤：
1. 执行 Policy 规则集（TestItem / BuyerManual 作用域）
   → 控制输出：RequiresPreWash、SampleMode、WashProvider、输入覆盖值
2. 根据控制输出展开激活的 RequirementGroups
   → EffectiveRequirementSnapshot（本次实际需要哪些参数）
3. 对每个需要的能力槽位（如 PreWashProcedure）选择提供者作用域与快照版本
4. 根据作用域依赖关系构建 DAG（而非固定线性列表）
5. 拓扑排序生成 EvaluationPlanSnapshot（LayerPlan 列表）
6. 保存 EffectiveRequirementSnapshot + EvaluationPlanSnapshot 到 CheckListItem
```

Pilling 例子动态计划可能为：

```text
1. Policy: BuyerManual(Mango) / TestItem 政策 → 输出 RequiresPreWash/SampleMode/WashProvider
2. PreparedProvider: ISO 6330（或 MieleProfile / AATCC 135/150）
   → 生成洗涤说明字段默认值
3. BuyerManualOverride: Mango manual 规则（依赖洗涤字段）
   → 覆盖/定制部分洗涤字段
4. OrderInputOverlay: 订单指定的 WashCycles 等
5. PillingMethod: ISO 12945-2（依赖洗涤条件与洗后样状态）
   → 生成 PillingGrade_Original / PillingGrade_Washed
```

执行顺序由依赖关系推导与拓扑排序得到，而非写死 buyer→standard；若 policy 输出 `RequiresPreWash = false` 且 `SampleMode = OriginalOnly`，第 2~4 步不进入计划，只执行 PillingMethod 产出原始样结果。

#### 3.4 按参数的来源优先级

为每个参数/需求增加可配置来源优先级（`SourcePrecedence`），例如：

```text
WashCycles:       OrderInput > BuyerManualRule > WashStandardDefault > ParamDefault
WashTemperature:  BuyerManualRule > WashStandardDefault > ParamDefault
PillingGrade:     PillingMethod（主方法结果，不允许其它层覆盖）
```

规则：

- 未显式声明时使用作用域默认优先级；
- 多候选同优先级 → 配置期报冲突；
- 结果参数可标记 `Sealed`（禁止下游覆盖），防止买家 manual 或订单意外改写标准测试结果。

#### 3.5 参数变体处理

两条路线：

1. **显式参数名 + 条件需求组（建议一期）**：在 `ParamDefinition` 显式定义 `PillingGrade_Original`、`PillingGrade_Washed`，由不同 `RequirementGroup` 激活；简单、可校验、可追溯。
2. **参数模板 + 实例维度（后续如有大量变体）**：定义 `PillingGrade` 参数角色 + 实例维度 `SampleState = Original|Washed`，由解析器展开；灵活但引入命名模板/展开规则，复杂度上升，等真实语料证明有必要再做。

#### 3.6 Buyer Manual 的职责细分

`BuyerManual` 不只是普通“买家限值覆盖”，建议显式区分三类职责：

| BuyerManual 内容 | 模型归属 |
|---|---|
| 条件与激活策略（什么情况要洗、原样/洗后样模式） | **RequirementPolicy 规则集**（输出控制字段） |
| 某几个洗涤字段的自定义生成逻辑 | **BuyerManual 覆盖规则集**（带 TargetParameters 与来源优先级） |
| 买家固定值/限值常量（如固定洗涤次数） | Buyer 默认/覆盖规则中的常量动作，或绑定默认值 |

Buyer Manual 仍是“作用域 + 规则集 + 策略”，不把专用逻辑写死在 Coordinator 代码中；旧简单买家可按同样方式表达并作为影子验证对象。

### 2.13.4 修正后的模型关系

```text
ParamDefinition（全局参数目录）
   ▲ 引用
   │
TestItem ── RequirementGroups（条件激活，引用 Policy 输出）
   │            └─ TestItemParameterRequirement（参数名/必填/缺失策略）
   │
RequirementPolicy（TestItem / BuyerManual 作用域规则集 → 控制输出）
   │
Standard / StandardFamily / ProcedureProfile
   ├─ ScopeRole（TestMethod / Preparation / EquipmentProfile / BuyerManual）
   ├─ ProvidedCapabilities（如 PreWashProcedure）
   ├─ ProvidedParameters（StandardParameterContribution）
   └─ RuleSetPublication（按作用域与版本发布的 Core 快照）
   │
Buyer / BuyerManual
   ├─ Policies（条件与提供者选择）
   └─ Override RuleSets（字段定制、限值覆盖）
   │
CheckListItem
   ├─ EffectiveRequirementSnapshot（本次激活的需求组）
   ├─ EvaluationPlanSnapshot（拓扑排序后的作用域层 + 版本）
   ├─ InputRequirements（订单/人工输入）
   ├─ ParameterResolution（来源/优先级/冲突/选定值）
   └─ ParamSet
```

Core 仍只做：拿到一个 `RuleSetSnapshot` + 条件字典，返回参数 + Trace；**需求激活、提供者选择、DAG 排序、优先级解析全部是宿主 Application 层的确定性解析逻辑**，在 `OdmNx.Host.Application/Orchestration` 独立测试。

### 2.13.5 难点与机制对照

| 业务难点 | 对应机制 |
|---|---|
| 某些买家要预洗，某些不要 | `RequirementGroup.ActivationCondition` + `RequirementPolicy` 控制输出 |
| 洗涤次数来自买家 manual 或每单指定 | 控制输出/输入覆盖 + 按参数来源优先级（OrderInput > BuyerManual > StandardDefault） |
| 洗涤字段来自 ISO 6330 / AATCC 135/150 | Preparation 作用域提供 `PreWashProcedure` 能力与字段 |
| Miele 无标准，只能按机型转换 | `ProcedureProfile` / `EquipmentProfile` 作用域，同样提供 `PreWashProcedure` |
| 买家 manual 自定义某些洗涤字段 | BuyerManual 覆盖规则集 + 来源优先级/Sealed 参数控制 |
| 条件决定 original-only 还是 original+washed | `SampleMode` 控制需求组激活；显式参数或后续变体模板 |
| “该调哪个 standard 的 rule” | 能力提供者选择（显式指定 > buyer manual > binding 默认），不再按 StructureId 猜 |
| 调度顺序复杂 | 作用域依赖 DAG + 拓扑排序生成 `EvaluationPlanSnapshot` |

### 2.13.6 案例二新增的待确认决策点

1. 控制输出（Control Outputs）的命名空间与表达方式：复用 Core AST 规则集 + 保留前缀，还是独立的 Policy 表达式模型？
2. `ProvidedCapabilities` 是挂在 Standard/StandardFamily 上，还是由独立的 `CapabilityProvider` / `ProcedureProfile` 聚合声明？
3. 能力槽位多提供者时的默认选择策略与配置期冲突校验规则。
4. 参数变体一期采用显式参数名+需求组，还是直接引入参数角色+实例维度模板？
5. 按参数来源优先级 `SourcePrecedence` 与 `Sealed` 标记挂在 `TestItemParameterRequirement`、Binding 还是有效契约上？
6. `OrderInputOverlay` 与 `ManualInput` 是否统一为运行期输入层，还是区分“订单覆盖”和“人工填写”？

## 2.14 案例三：N/A 适用性判定与订单强制覆盖

> 本节整理 N/A 业务场景讨论与已确认决策。
> 结论：**N/A 不能当作“参数缺失”或“条件不满足”，应作为独立的应用性判定（Applicability）层，在需求展开和规则执行之前短路整个作用域；通过 `ApplicabilityPolicy + ApplicabilityResolver + OrderOverride` 可优雅解决，Core 计算逻辑不需要改。**

### 2.14.1 N/A 的三类来源

| 来源 | 示例 | 归属 |
|---|---|---|
| **标准固有排除** | ISO 13936-1/-2 明确针织结构面料/织物不适用于测试 | `Standard` / `StandardFamily` 的 `ApplicabilityPolicy` |
| **买家 manual 排除** | 必须是某种纤维混合、或最大成分含量属于某大类才做；否则 N/A | `BuyerManual` 作用域的 `ApplicabilityPolicy` |
| **订单强制覆盖** | 所有文件都标 N/A，但当前订单指定“一定要做” | `OrderOverride` / 检查项显式指令，优先级最高 |

N/A 与“参数缺失 / 条件 Unknown”完全不同：

- 参数缺失/Unknown 是执行到某个参数时无法产出；
- N/A 是决定不进入这条测试/标准/需求组的执行，是终止性的业务判定，需要理由、来源、可追溯。

### 2.14.2 现有模型的缺口

2.13 已补充 `RequirementGroup` 和 `RequirementPolicy`，但仍需：

1. `RequirementGroup` 激活只能决定“要不要某些参数”，无法表达“整个测试项/标准不适用，什么都不做、直接 N/A”；
2. Applicability 需要早于需求展开和规则执行决定，否则会先执行规则再发现不适用；
3. 需要把 N/A 作为一等结果状态保存到 CheckListItem / 报告层，而不是让缺失校验报错；
4. 需要显式订单强制覆盖模型，并保留“原本所有来源都判 N/A”的审计记录。

### 2.14.3 建议补充的模型

#### 3.1 `ApplicabilityPolicy`：作用域级 N/A 规则

```text
ApplicabilityPolicy
  PolicyId
  ScopeType / ScopeKey          → 挂在哪个作用域
  TargetType / TargetKey?       → 判定对象：TestItem / Standard / RequirementGroup / Parameter?
  Condition                     → 复用 Core 条件表达式 AST，基于输入条件求值
  Outcome                       → NotApplicable / Applicable（可选显式）
  ReasonCode                    → 稳定原因码，如 STANDARD_SCOPE_EXCLUDED / BUYER_MANUAL_EXCLUSION
  ReasonText                    → 可读原因
  Version / Status              → 随作用域快照版本化发布
```

示例：

- ISO 13936-1 的 Standard 级 ApplicabilityPolicy：`FabricStructure == "Knitted"` → `NotApplicable`，ReasonCode `STANDARD_SCOPE_EXCLUDED`；
- BuyerManual 级 ApplicabilityPolicy：如 `FiberContent.Cotton >= 0.8`、`All(FiberList, ...)` 或 `MaxComponentCategory == "Cellulosic"` → `NotApplicable`，ReasonCode `BUYER_MANUAL_EXCLUSION`。

也可复用 `RequirementPolicy` 的 Core 规则集机制，通过控制输出（如 `__policy.Applicability`、`__policy.ReasonCode`）产生判定；但 N/A 需要稳定结构化结果与优先级裁决，建议以独立 `ApplicabilityPolicy` 建模，内部表达式复用 Core AST 求值。

#### 3.2 `ApplicabilityOverride` / `OrderOverride`

```text
ApplicabilityOverride
  TargetType / TargetKey       → TestItem / Standard / RequirementGroup
  Mode: ForceTest              → 强制适用
  Source: Order/CheckList 指令
  AuthorizedBy / Reason        → 操作人、原因（审计）
  PolicyAllowed?               → 是否受业务规则允许（Standard/TestItem 可配置 AllowOrderOverride）
```

作为运行期显式输入/指令记录在 CheckListItem 上，不散落在规则里。

#### 3.3 `ApplicabilityResolver`：应用性判定解析器

放在宿主 `OdmNx.Host.Application/Orchestration`，在 `EvaluationPlanResolver` 之前或同一流程首阶段执行：

```text
输入：TestItem + 选中的 Standard/BuyerManual + 输入条件 + OrderOverride

1. 收集相关作用域的 ApplicabilityPolicy（Standard、TestItem、BuyerManual）
2. 按各自版本使用 Core AST 求值条件，产生 ApplicabilityDecision 候选
3. 按优先级裁决：
   - OrderOverride(ForceTest) 且允许/已授权 → ForcedApplicable（最高优先级）
   - 任一作用域 ApplicabilityPolicy 判 NotApplicable（且无强制覆盖）→ NotApplicable
   - 否则 Applicable
4. 产出 ApplicabilityDecision 列表 + 最终 verdict，写入 CheckListItem 快照
5. 根据 verdict：
   - Applicable / ForcedApplicable → 进入 RequirementGroup 展开与 EvaluationPlan
   - NotApplicable → 终止对应范围，不生成参数（或按约定写入 N/A 字面量），记录 N/A 状态与原因
```

默认优先级：

```text
OrderOverride(ForceTest, 已授权/允许)
  > Standard/TestItem/BuyerManual NotApplicable
  > 默认 Applicable
```

- Standard 与 BuyerManual 同时判 N/A：两条 N/A 记录都保留，最终 N/A；展示时全部展示；
- 若某来源显式判 Applicable 而另一来源判 N/A：除已授权 OrderOverride 外，默认 N/A 优先（标准固有排除不得被普通买家配置静默覆盖）；
- OrderOverride 强制适用时，不删除原有 N/A 判定，而是记录 `ForcedApplicable` 并保存被覆盖的原始 N/A 决策，形成审计链。

#### 3.4 结果与状态模型

```text
ApplicabilityDecision
  TargetType / TargetKey
  Verdict: Applicable | NotApplicable | ForcedApplicable
  SourceType / SourceKey
  PolicyId / PolicyVersion / RuleId?
  ReasonCode / ReasonText
  OverriddenBy?（OrderOverride 引用）
  ConditionEvidence?（求值时的关键输入，可选）

CheckListItem / EvaluationResult
  ApplicabilityDecisions
  EvaluationOutcome: Completed | NotApplicable | PartiallyNotApplicable | ForcedCompleted
```

行为约定：

- TestItem 整体 N/A：`EvaluationOutcome = NotApplicable`，不执行需求展开与规则；必填参数校验把 N/A 视为终态，不算缺失；
- 多标准中某个 Standard N/A：其他标准继续执行，`PartiallyNotApplicable`，N/A 标准对应参数/要求标记 N/A；
- OrderOverride 生效：`ForcedCompleted`（或 Completed + 覆盖标记），正常生成参数，同时保留原始 N/A 与覆盖记录；
- 报告/展示层将 N/A 映射为业务上的 "N/A"，不能静默当作 `false`/`Unknown`/空参数；
- **按已确认决策：允许把字面量 `"N/A"` 写入 ParamSet**（与 ApplicabilityDecision/EvaluationOutcome 状态并存，供报告/下游直接消费）。

### 2.14.4 具体执行过程

#### 场景 A：标准固有 N/A

- 选择 ISO 13936-1；输入 `FabricStructure = "Knitted"`；
- Standard 级 ApplicabilityPolicy 命中 → `NotApplicable`，reason `STANDARD_SCOPE_EXCLUDED`；
- `EvaluationPlanResolver` 不生成该标准层计划，不执行其规则；
- 结果：`NotApplicable`，参数按约定写入 `"N/A"`（或状态标记），不报缺失；展示理由“针织结构不适用于 ISO 13936-1”。

#### 场景 B：买家 Manual N/A

- 标准层本身适用；BuyerManual applicability 条件（如纤维混合/最大成分类别）命中 → `NotApplicable`，reason `BUYER_MANUAL_EXCLUSION`；
- 结果同上，来源指向 BuyerManual 版本与规则 Id。

#### 场景 C：订单强制测试

- 标准与 buyer manual 均判 N/A；
- 当前 CheckListItem/Order 指定 `ForceTest = true`（且已授权、配置允许）；
- `ApplicabilityResolver` 输出 `ForcedApplicable`：保留原 N/A 决策、正常生成 EvaluationPlan 并执行；`EvaluationOutcome = ForcedCompleted`；
- 最终报告展示正常结果，审计可看到“原本 N/A、被订单覆盖、覆盖人/原因/时间”。

#### 场景 D：多标准混合

- Standard A 适用、Standard B 因针织结构 N/A；
- B 的需求与规则不进入计划，A 正常执行；
- 结果 `PartiallyNotApplicable`，B 涉及参数/标准状态为 N/A。

### 2.14.5 与 2.13 模型的衔接

- `RequirementGroup` 负责“适用时需要哪些参数”；
- `ApplicabilityPolicy` 负责“是否适用、要不要进入这个作用域”，优先级更靠前；
- `EvaluationPlanResolver` 流程变为：

```text
1. ApplicabilityResolver：
   执行 Standard / TestItem / BuyerManual 的 ApplicabilityPolicy
   应用 OrderOverride 裁决 → ApplicabilityDecision + EvaluationOutcome
2. 若整体 N/A → 直接返回 N/A 结果（不展开需求、不加载规则快照；按约定写入 N/A 字面量）
3. 否则按作用域过滤（跳过 N/A 的 Standard 等）
4. 执行 RequirementPolicy 产出控制输出
5. 展开激活的 RequirementGroups（EffectiveRequirementSnapshot）
6. 能力提供者选择 + 依赖 DAG + 拓扑排序 → EvaluationPlanSnapshot
7. 调 Core 执行，合并 ParameterResolution
8. 校验时把 N/A 视为终态，不计缺失
```

### 2.14.6 已确认决策

1. **N/A 粒度**：一期支持作用域级（TestItem / Standard 作用域）即可。
2. **结果表达**：可以把字面量 `"N/A"` 写入 ParamSet（与 ApplicabilityDecision/EvaluationOutcome 状态一起使用）。
3. **OrderOverride 权限**：允许在 Standard/TestItem 上配置是否允许订单强制覆盖（`AllowOrderOverride`），并按角色授权。
4. **买家 waiver 边界**：普通 BuyerManual 不能无授权覆盖标准固有排除；任何 waiver/强制适用需要显式授权（OrderOverride/授权操作）。
5. **N/A 条件依赖时机**：选择更完善的方案——ApplicabilityPolicy 支持依赖声明；默认在计划前基于输入条件/订单字段求值，若条件依赖已生成参数则声明后置阶段（拆分前置/后置 Applicability 评估）。
6. **多来源 N/A 原因展示**：全部保留并全部展示，不隐藏任何来源的 N/A 判定。

### 2.14.7 案例三补充原则：Core 计算逻辑不可变，Application 协议可小幅演进

- **Core 计算逻辑不可变**：`ParamEngine.Core` 的 AST、求值语义、三值逻辑、静态校验规则与无状态确定性计算是纯净核心，不因宿主外壳/聚合模型变化而修改；
- **Application 交换协议可调整**：如果宿主外壳/外层模型变化较大，允许小幅调整 `ParamEngine.Application` 层的字段需求/请求响应协议（新增或调整字段，保持版本化、向后兼容优先）；
- 调整协议时必须同步 `contracts/evaluation-contract.v1.json` 与 `docs/04-integration-contract.md`，不得反向把宿主概念引入 Core 计算逻辑。

## 2.15 案例四：买家套餐（BuyerPackage）多选与套餐行解析

> 本节整理“买家 manual 套餐竞态关系”案例讨论与已确认决策。
> 核心判断：这是宿主配置模型与前后端数据交互的问题，**不影响 Core 计算逻辑**；但需要在宿主模型里显式引入 `BuyerPackage / PackageItemLine / PackageSelection`，把套餐选择从单一 `MenuName` 标量中解放出来。

### 2.15.1 问题本质

旧结构中：

- `ConditionPool` 只有一个 `MenuName` 字段；
- 旧 `old-schema` 隐式假设：多个套餐一起下发时，同一项目逻辑相同，可取其中一个 `MenuName` 做判断；
- 但实际业务中，买家 manual 不是单一套餐：
  - 多个套餐里对某个项目的描述或做法可能相同，也可能不同；
  - 买家可能从不同套餐中抓取不同测试项目，同时用于同一测点（如 Item1 来自套餐 A，Item2 来自套餐 B，同时用于 001 测点）；
  - 因此“ConditionText / 条件上下文到底放哪个套餐索引”无法靠一个 `MenuName` 标量表达。

这属于宿主配置模型与前后端数据交互问题，但需要在新架构里显式建模，不能继续依赖隐式假设。

### 2.15.2 对最新架构设计的影响

| 层面 | 是否受影响 | 说明 |
|---|---|---|
| `ParamEngine.Core` 计算语义 | **不受影响** | 条件、参数值仍是普通字典/数组/对象；AST 已支持嵌套路径、`index`、`any` 等 |
| `ParamEngine.Application` 交换协议 | **基本不需要改；可小幅演进** | 条件字典可承载结构化套餐上下文；如未来需要把套餐选择作为一等字段，可按 §2.14.7 原则小幅新增可选字段并版本化 |
| 外层宿主模型 | **需要补充模型** | 显式 `BuyerPackage / PackageItemLine / PackageSelection`，纳入 `EvaluationPlanSnapshot` / `ParameterResolution` |
| 现有 Buyer 作用域 | **需要细化** | Buyer 下有多个套餐，按套餐行/测试项产生作用域与覆盖，不再仅用单一全局 Buyer 作用域 |

### 2.15.3 建议补充的宿主模型

#### 1. 配置态：`BuyerPackage` + `PackageItemLine`

```text
Buyer
  └─ Packages: List<BuyerPackage>

BuyerPackage
  PackageId
  BuyerId
  MenuName / PackageCode   ← 展示/兼容标识，不再作为逻辑判断唯一依据
  Version / Status
  Lines: List<PackageItemLine>

PackageItemLine
  LineId
  TestItemId? / StandardFamilyId? / StandardId?
  RequirementOverrides?     ← 该套餐行对 item 需求的追加/覆盖
  RuleSetRef / RuleSetPublicationRef  ← 该套餐行的规则/限值/方法覆盖
  Priority? / IsDefault?
```

- 每个套餐行可定义其负责的 `TestItem/Standard` 的规则、需求、覆盖；
- 同套餐内不同 item 行可有不同逻辑；不同套餐可对同一 item 给出不同描述/做法；
- 套餐行行为遵守 2.13 的 `RequirementPolicy` / `BuyerManual override` / `SourcePrecedence`；
- 套餐行可作为独立作用域 `ScopeType=BuyerPackageItem` 发布/引用规则集快照。

#### 2. 运行/选择态：`PackageSelection`

```text
PackageSelection（挂在 CheckListItem / TestPoint 上）
  TargetKey            ← 测点 / TestItem / Standard 组合
  PackageId
  PackageVersion
  PackageItemLineId
  MenuNameSnapshot     ← 仅审计/展示用
  SelectedBy           ← 用户/订单规则/默认
```

示例：

```text
001 测点：
  Item1 → Package A / Line A-001 / MenuName="A套餐"
  Item2 → Package B / Line B-017 / MenuName="B套餐"
```

`EvaluationPlanSnapshot` 记录每层对应的套餐行来源，例如：

```text
[
  { Layer: "Package:A/Item1", ScopeType: "BuyerPackageItem", ScopeKey: "pkgA-line1", RuleSetVersion: "..." },
  { Layer: "Package:B/Item2", ScopeType: "BuyerPackageItem", ScopeKey: "pkgB-line17", RuleSetVersion: "..." },
  { Layer: "Standard:ISO12945-2", ... }
]
```

#### 3. 多套餐冲突/竞态策略

旧架构“取其中一个 `MenuName` 判断”是隐式假设，新架构需显式化：

```text
PackageSelectionPolicy
  - ExplicitPick：用户/订单显式选择某个套餐行（最高优先）
  - Priority：套餐/套餐行声明优先级
  - EquivalentDedupe：配置上声明若干套餐行逻辑等价，可去重取一
  - ConflictError：无法判断时配置期/运行期报冲突，不静默取第一个
```

- 同一 item 被多个选中套餐同时提供且逻辑不同 → 必须显式指定主套餐行或优先级，否则 **ConflictError 暴露**；
- 若业务上确实“逻辑相同，取一即可”，通过显式配置 `EquivalentDedupe`（或比较发布后规则集快照内容哈希辅证）实现，不得程序默认假设；
- `ParameterResolution` 保留每个套餐行候选及来源，便于审计与双跑对比。

### 2.15.4 条件上下文与 `MenuName` 兼容

不要再把单个套餐索引作为全局条件驱动所有规则；推荐按评估目标解析出结构化上下文放入 `conditions`：

```json
{
  "Manual": {
    "SelectedPackage": {
      "PackageId": "pkg-A",
      "MenuName": "A套餐",
      "PackageItemLineId": "line-A-001",
      "TestItemId": "Item1"
    },
    "Selections": [
      { "TestItemId": "Item1", "PackageId": "pkg-A", "MenuName": "A套餐", "LineId": "line-A-001" },
      { "TestItemId": "Item2", "PackageId": "pkg-B", "MenuName": "B套餐", "LineId": "line-B-017" }
    ]
  }
}
```

- 规则可读取 `Manual.SelectedPackage.PackageId / MenuName`；
- 跨套餐判断可由 `Manual.Selections` 数组配合 AST 的 `any` / `index` / 嵌套路径完成；
- 更推荐：套餐专属逻辑放在该套餐行作用域规则集里，由计划解析选择正确快照，不在共享规则里按 `MenuName` 分支；
- 旧规则若仍引用顶层 `MenuName`，宿主将其作为兼容字段填入“当前评估项对应套餐名”，但标记为兼容/展示字段，不再鼓励新规则使用；
- Application 协议目前不需要改变：`conditions` 可承载上述结构化对象；如后续需要把套餐选择/作用域标识作为协议一等字段（供 trace/审计），可按 §2.14.7 原则小幅新增可选字段并版本化。

### 2.15.5 套餐问题的三层区分

1. **套餐定义（配置态）**：`BuyerPackage` / `PackageItemLine` 有哪些 item、方法、规则、限值、需求覆盖；
2. **套餐选择（运行态）**：本次测点/检测单从哪些套餐行取值、来源与选择记录；
3. **参数解析（结果态）**：多套餐行/标准/买家覆盖对同一参数产生候选时按显式策略裁决并记录来源。

与 2.13 / 2.14 的衔接：

- `RequirementPolicy` / `CapabilityProvider` 可用于表达套餐行内条件与洗涤提供者等逻辑；
- `ApplicabilityPolicy` 可挂在套餐行作用域上；
- 多套餐冲突复用“候选 + 优先级 + 冲突校验”机制，不再使用“靠 `MenuName` 取第一个”的隐式规则；
- 旧买家逻辑中“多套餐取一”的假设在影子验证时作为显式差异来源登记，不能静默消失。

### 2.15.6 已确认决策

1. **套餐选择粒度**：暂不确定，先保持设计可扩展（支持 CheckListItem / TestPoint / TestItem / Standard 组合粒度），不在当前阶段锁死；后续按真实业务再收敛。
2. **`MenuName` 兼容**：保留顶层 `MenuName` 兼容/展示字段；新逻辑使用 `Manual.SelectedPackage` / `Manual.Selections` 结构化上下文（已确认认可）。
3. **多套餐同 item 冲突**：默认以 `ConflictError` 暴露，不静默取第一个；人工手选属于最外层交互，本阶段不纳入模型/协议设计（只保留选择入口的扩展位）。
4. **版本化**：采用建议方案——`BuyerPackage` 整体版本可追溯，`PackageItemLine` / `BuyerPackageItem` 作用域规则集独立快照发布；运行时固定版本快照，保证可重放与审计。



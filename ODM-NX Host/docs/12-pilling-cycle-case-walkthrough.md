# 12 实际案例走查：BuyerCode + 套餐 + FiberContent → PillingCycle / Mode

对应夹具与测试：

- 推荐类别版 DSL：`tests/fixtures/standard-logic/pilling-cycle-sfl-ngb-10001-category.v1.dsl`
- 名称枚举版 DSL（对照用）：`tests/fixtures/standard-logic/pilling-cycle-sfl-ngb-10001.v1.dsl`
- Authoring 测试：`tests/OdmNx.Host.Authoring.Tests/PillingCycleAuthoringTests.cs`、`PillingCycleCategoryAuthoringTests.cs`
- Host 全链路测试：`tests/OdmNx.Host.Infrastructure.Tests/PillingCycleFixtureTests.cs`

## 1. 业务语义与当前假设

- `BuyerCode == "SFL_NGB_10001"` 时整条逻辑生效；
- `MenuName` 二级含义：`Woven Package` 对应 ISO 12945-2，其他套餐对应 ISO 12945-1（买家 modified method 不影响本判断）；
- Woven Package → `PillingCycle = 2000`，不区分纤维成分；
- 其他套餐（Knit）按纤维类别合计占比最大者判定（类别来自纤维库属性 `Category`，不枚举纤维名称）：
  - 植物类（`Plant`）合计最大且 >0 → `14400`；
  - 动物类（`Animal`）合计最大且 >0 → `7200`；
  - 合成/人造类（`Synthetic` + `ManMade`）合计最大且 >0 → `10800`；
- `Mode` 默认 `"Original-Sample Mode"`，由 `TestItemParameterRequirement` 的 `MissingPolicy = UseDefault` 提供（P8-01 只在没有规则产出 Mode 时填充），规则集中不再写 Mode 默认规则；
- 当前优先级采用：**Woven > 类别合计最大者**；并列时优先级为 Plant > Animal > Synthetic/ManMade（类别版 DSL 用 `>=` 配合规则顺序实现）；
- 若没有任何规则产出 `PillingCycle`（未知成分/无多数），视为需求缺失，交由 P8-01 人工裁定，不静默取默认值；
- `PillingCycle` 输出数值（`ParamDefinition.ValueType = Number`，`Unit = "revs"`）；如需旧格式字符串可在外部适配层格式化。

## 2. 原架构 Formula 写法（概念对应）

旧表格公式：

```text
Condition: BuyerCode + FiberContent + MenuName
Formula:   BuyerCode + FiberContent + MenuName → PillingCycle
```

旧聚合大致表达为：

```text
Formula
  Name = PillingCycleDerivation
  ParamName = PillingCycle
  ConditionFields = [BuyerCode, FiberContent, MenuName]
  ExpressionTemplate = "Equal{BuyerCode} + Equal{MenuName} + Compare{FiberContent} -> PillingCycle"

ParamStructure
  ParamName = PillingCycle
  Schema = Number(unit=revs)

ParamRule (示例)
  RuleId = ...
  ConditionPattern:
    EqualMatches BuyerCode = SFL_NGB_10001
    EqualMatches MenuName = Woven Package
  Result: PillingCycle = 2000
```

旧 `ConditionPattern` 只支持 Equal/Comparison/In/Composite/AssignMatches 等单字段模式，**没有 `filter/map/sum/any` 集合聚合能力**。因此原架构下 `FiberContent` 的二级表达通常需要：
- 宿主侧先把 FiberContent 预处理成 `FiberDominantType` / `FiberContent.Wool` 等扁平字段；或
- 为每种纤维组合拆很多 `ParamRule`。

新 AST 可以直接在条件中表达二级表达式，不需要宿主预处理。

## 3. DSL 配置

完整 DSL 见夹具：

```text
ruleset version "1.0.0" schemaVersion "1.0"

rule R-PILLING-WOVEN-2000 priority 10 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName == "Woven Package"
then {
  PillingCycle = 2000
}

rule R-PILLING-PLANT-MAJORITY-14400 priority 20 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    plantPct > 0 and plantPct >= animalPct and plantPct >= syntheticPct
  )
then {
  PillingCycle = 14400
}

rule R-PILLING-ANIMAL-MAJORITY-7200 priority 30 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    animalPct > 0 and animalPct >= plantPct and animalPct >= syntheticPct
  )
then {
  PillingCycle = 7200
}

rule R-PILLING-SYNTHETIC-MAJORITY-10800 priority 40 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0) then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    syntheticPct > 0 and syntheticPct >= plantPct and syntheticPct >= animalPct
  )
then {
  PillingCycle = 10800
}
```

> `stopOnMatch = true` 用于表达“第一条命中的分类规则优先”：Woven 优先，其余按类别合计最大者判定；并列时 Plant > Animal > Synthetic/ManMade。`Mode` 默认值不再写入规则集，而由 `TestItemParameterRequirement` 的 `MissingPolicy = UseDefault` 在 P8-01 需求验收阶段补充（没有规则产出 Mode 时生效），因此不会被 `stopOnMatch` 截断。

## 4. 进入 AST 的流程

```text
DSL 文本
  → Lexer（带行列 token）
  → Parser（DSL AST）
  → Lowering → Core AST
      ├─ ComparisonNode（BuyerCode / MenuName）
      ├─ AnyNode / FilterExpression → MapExpression → FunctionExpression("sum")（按类别聚合占比）
      ├─ LetExpression（plantPct / animalPct / syntheticPct）
      └─ AssignAction（PillingCycle；Mode 由需求默认值产生）
  → RuleSetSnapshot
  → RuleSetValidator
  → CanonicalJson + SHA-256
  → RuleSetPublication（Draft → Published → Active）
  → ScopedRuleSetProvider → Core ParamEngineRuntime
```

植物多数规则的核心 AST 片段结构（节选）：

```json
{
  "$type": "comparison",
  "left": {
    "$type": "function",
    "name": "sum",
    "arguments": [
      {
        "$type": "map",
        "collection": {
          "$type": "filter",
          "collection": { "$type": "field", "path": "FiberContent" },
          "itemVariable": "f",
          "predicate": {
            "$type": "comparison",
            "left": { "$type": "field", "path": "f.Category" },
            "operator": "Equal",
            "right": { "$type": "literal", "value": "Plant" }
          }
        },
        "itemVariable": "f",
        "body": { "$type": "field", "path": "f.Percent" }
      }
    ]
  },
  "operator": "GreaterThanOrEqual",
  "right": { "$type": "variable", "name": "animalPct" }
}
```

## 5. Host 完整判断链路（ConditionText）

测试中的请求结构：

```text
EvaluationRequest
  TestItemId = "DIM_001"
  BuyerId = "SFL_NGB_10001"
  PackageSelections = [ PKG-WOVEN/L-W 或 PKG-KNIT/L-K ]
  Inputs = {
    BuyerCode = "SFL_NGB_10001",
    FiberContent = [
      { Name = "Cotton", Category = "Plant", Percent = 70 },
      { Name = "Polyester", Category = "Synthetic", Percent = 20 },
      { Name = "Ramie", Category = "Plant", Percent = 10 }
    ]
  }
```

流转与判断顺序：

1. `PackageSelectionResolver`：根据 `BuyerId` + 显式/默认策略选出套餐行，产出 `PackageSelectionDecision`（PackageId / MenuName / LineId）；
2. `RuntimeConditionContextBuilder`：
   - 请求 `Inputs` 进入条件上下文；
   - 结构化附加 `Manual.SelectedPackage.MenuName / PackageId / PackageLineId / TestItemId`；
   - 兼容字段 `MenuName`（若输入未显式提供）；
3. `EvaluationPlanResolver`：加载 `Buyer` 的 `BuyerManualPolicy(OverrideRuleSet)`，生成 `BuyerManual:SFL_NGB_10001:PillingCyclePolicy` 层，引用 `Buyer:SFL_NGB_10001@1.0.0`；
4. `ScopedRuleSetProvider` 找到 Active 发布快照 `RuleSetSnapshot`；
5. Core `ConditionEvaluator` 按 Priority 执行：
   - P10 Woven：`Manual.SelectedPackage.MenuName == "Woven Package"` 命中 → `PillingCycle = 2000`，stop；
   - 否则 P20 Plant 多数：Plant 合计 >0 且 >= Animal 合计、>= Synthetic+ManMade 合计 → `14400`，stop；
   - 否则 P30 Animal 多数：Animal 合计 >0 且 >= Plant 合计、>= Synthetic+ManMade 合计 → `7200`，stop；
   - 否则 P40 Synthetic+ManMade 多数：合计 >0 且 >= Plant 合计、>= Animal 合计 → `10800`，stop；
   - 否则没有 PillingCycle → P8-01 需求验收作为缺失项进入人工裁定；
6. P8-01 需求验收：`TestItemParameterRequirement` 中 `Mode` 的 `MissingPolicy = UseDefault` 填入 `"Original-Sample Mode"`；`PillingCycle` 若缺失则标记人工裁定；
7. `EvaluationRunResult` 汇总 `Parameters`、`ParameterResolutions`、`LayerExecutions`、`RuleTraces` 与 `Validation`。

## 6. 实际测试结果

`PillingCycleFixtureTests` 已通过以下场景：

| 场景 | 套餐 | FiberContent（Category） | PillingCycle | Mode |
|---|---|---|---:|---|
| Woven 优先 | PKG-WOVEN | Synthetic 100% | 2000 | Original-Sample Mode |
| 植物多数 | PKG-KNIT | Plant 70, Synthetic 20, Plant 10 | 14400 | Original-Sample Mode |
| 植物多数但含动物纤维 | PKG-KNIT | Plant 60, Animal 10, Synthetic 30 | 14400 | Original-Sample Mode |
| 动物多数 | PKG-KNIT | Animal 60, Plant 30, Synthetic 10 | 7200 | Original-Sample Mode |
| 合成/人造多数 | PKG-KNIT | Synthetic 50, ManMade 10, Plant 40 | 10800 | Original-Sample Mode |

测试同时断言 `Validation.Status = Valid`、`Mode` 的验收状态为 `FilledByDefault`、所有 `ParameterValidations = Valid`。另外，Authoring 独立测试验证了 DSL 编译、类别多数语义以及规范 JSON 不枚举纤维名称。

## 6.1 类别语义版本（当前推荐并作为 Host 全链路夹具）

> 规则集内的所有 `AssignAction.TargetParameter` 在 Authoring 阶段都必须能解析到 Active 的 `ParamDefinition`（`PillingCycle` / `Mode` 均需预置），否则 Preview / CreateDraft / UpdateSource 会被语义校验阻断。

用户指出 manual 语义是“植物纤维含量最多时 14400”，而不是枚举纤维名称。当前架构可以直接表达：

- 纤维库负责把输入 `FiberContent: [{ Name, Percent }]` 归一化为 `[{ Name, Category, Percent }]`（`Category = Plant / Animal / Synthetic / ManMade`）；
- 规则只依赖纤维属性 `f.Category` 和 `f.Percent`，不再枚举 Cotton/Ramie/Polyester 等名称；
- 用 `let` 先计算三个类别合计，再比较最大者：

```text
rule R-PILLING-PLANT-MAJORITY-14400 priority 20 stopOnMatch true
when BuyerCode == "SFL_NGB_10001"
  and Manual.SelectedPackage.MenuName != "Woven Package"
  and (
    let plantPct = if any(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent > 0)
      then sum(map(filter(FiberContent, f => f.Category == "Plant"), f => f.Percent)) else 0 in
    let animalPct = if any(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent > 0)
      then sum(map(filter(FiberContent, f => f.Category == "Animal"), f => f.Percent)) else 0 in
    let syntheticPct = if any(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent > 0)
      then sum(map(filter(FiberContent, f => f.Category in ["Synthetic", "ManMade"]), f => f.Percent)) else 0 in
    plantPct > 0 and plantPct >= animalPct and plantPct >= syntheticPct
  )
then {
  PillingCycle = 14400
}
```

完整类别版规则见 `tests/fixtures/standard-logic/pilling-cycle-sfl-ngb-10001-category.v1.dsl`，Authoring 测试见 `tests/OdmNx.Host.Authoring.Tests/PillingCycleCategoryAuthoringTests.cs`，Host 全链路测试见 `tests/OdmNx.Host.Infrastructure.Tests/PillingCycleFixtureTests.cs`。测试断言规范 JSON 中不包含 `Cotton`/`Polyester` 等名称，仅包含 `f.Category` 等属性路径，并验证 Plant/Animal/Synthetic 三种多数场景及“含少量动物但植物仍最多”的场景。

说明：如果 fiber library 直接输出 `FiberContentSummary`（例如各类别占比/主导类别），也可以把汇总字段直接传入条件上下文，使规则更短；但“输入归一化由外层/纤维库完成，Core 只消费结构化属性”的边界不变。Core 不需要为了这个例子新增专用函数。

## 7. 已确认的业务口径

1. 按原文“majority fibers”理解：比较各类别合计占比，最大者为结果；并列时优先级 Plant > Animal > Synthetic/ManMade。
2. 不固定 `>50%`，采用“类别合计最大且 >0”的相对多数；这是更一般化的语义，`>50%` 只是其特例。
3. 具体纤维属于哪个类别由外层纤维库提供 `Category` 属性；规则不维护纤维名称清单，因此清单变化无需改规则。
4. 无规则命中（无成分/全 0）时走 P8-01 人工裁定，不静默兜底 `PillingCycle`。
5. `PillingCycle` 输出数值，单位 `revs` 由 `ParamDefinition.Unit` 表示；旧格式字符串由外部适配层转换。
6. `Mode` 默认值由 `TestItemParameterRequirement.MissingPolicy = UseDefault` 提供，规则集只负责 `PillingCycle`。

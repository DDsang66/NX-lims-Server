# 16 参数回流条件可见性（P8-05）

> 状态：**已实现（2026-12-25）**。控制哪些已生成/输入参数可进入后续规则层的条件上下文；不影响最终 `Parameters`、需求验收与 P8-02 校验。

## 1. 声明

默认全部允许回流（`IsEligibleAsCondition = true`），显式关闭：

- `TestItemParameterRequirement.IsEligibleAsCondition`
- `TestItemStandardBinding` 额外需求复用同一需求实体
- `StandardParameterContribution.IsEligibleAsCondition`（Standard / StandardFamily / ProcedureProfile）

不放在 `ParamDefinition` 上，避免全局一刀切。

## 2. 运行时

- `EffectiveRequirement.IsEligibleAsCondition` 进入计划；
- `EvaluationPlanLayer.HiddenConditionParameters` 记录层内不可回流参数；
- `EvaluationPlanSnapshot.HiddenConditionParameters` 记录解析期确定的不可回流集；
- 候选裁决时 `SelectedParameterCandidate.IsEligibleAsCondition` 跟随最终选中来源；最终来源变化时同步更新 `hiddenFromConditions`；
- 需求层声明 false 时该参数始终隐藏（即使来源贡献允许回流）；
- `RuntimeConditionContextBuilder.Build`：
  - 过滤 `hiddenFromConditions` 中的前序生成值；
  - 过滤同名的请求 `Inputs`；
  - `CapabilityProvider.*` 宿主内部保留控制键始终不进入规则条件；
  - 仍附加结构化 `Manual` 上下文。
- `ParameterResolution` 记录 `IsEligibleAsCondition`；
- 隐藏参数仍进入 `Parameters`、`ParameterResolution`、需求验收与 P8-02 校验。

## 3. 计划期配置检查

若某层 `RequiredInputs` 依赖的参数被需求层或最终提供者贡献声明为不可回流，计划解析阶段返回：

```text
HOST_CONFIGURATION_CONFLICT
详情含 CONDITION_NOT_ELIGIBLE
```

避免运行期规则条件静默求值为 Unknown。

## 4. 持久化

迁移：`AddConditionEligibility`（新增列默认 `true`，保持旧配置兼容）：

- `test_item_parameter_requirements.is_eligible_as_condition`
- `test_item_standard_binding_requirements.is_eligible_as_condition`
- `standard_parameter_contributions.is_eligible_as_condition`
- `standard_family_parameter_contributions.is_eligible_as_condition`
- `procedure_profile_parameter_contributions.is_eligible_as_condition`

已同步 `database/schema-v1.sql`。

## 5. 测试

`CapabilityProviderResolutionTests` 覆盖：

- 需求级不可回流：生成值与同名 `Inputs` 均不进入后续规则条件，最终 `Parameters`/验收/校验仍正常；
- 贡献级不可回流：不进入后续条件，但保留在 `Parameters`、`ParameterValidations`，`ParameterResolution.IsEligibleAsCondition=false`；
- 隐藏参数被 `RequiredInputs` 依赖 → `HOST_CONFIGURATION_CONFLICT` + `CONDITION_NOT_ELIGIBLE`；
- 既有默认 true 行为保持全部通过。

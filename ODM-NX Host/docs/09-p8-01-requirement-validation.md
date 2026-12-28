# 09 P8-01 需求满足性校验、缺失策略与默认值补偿

对应阶段：**Phase 8 / P8-01（已确认并实现）**。
对应代码：

- Contracts：`src/OdmNx.Host.Application/Contracts/RuntimeContracts.cs`
- Orchestration：`src/OdmNx.Host.Application/Orchestration/EvaluationOrchestrator.cs`
- Plan：`src/OdmNx.Host.Application/Orchestration/EvaluationPlanResolver.cs`（参数级 N/A 需求保留并标记 `IsNotApplicable`）
- 测试：`tests/OdmNx.Host.Infrastructure.Tests/RuntimeOrchestrationTests.cs`

本条目属于**运行时内部编排能力补齐 + 中性结果协议小扩展**；不涉及外部包装/旧宿主适配，不新增数据库表。

## 1. 已确认设计

1. 必填缺失仍返回 `EvaluationRunResult`（不直接 `Result.Fail`），通过 `Validation` 区块标记人工裁定；
2. `UseDefault` 区分：
   - 规则正常未产出 → 正常补默认值 `FilledByDefault`，无需人工裁定；
   - 规则失败/Unknown/必填赋值跳过 → 默认值仅作兜底 `FallbackDefaultApplied`，需人工裁定；
3. `UseSupplementRule` 严格要求最终来源为匹配的绑定补充规则层；`SourcePreference` 作为来源过滤；多个补充层值冲突时标记冲突转人工裁定；
4. `Diagnostics` 保持为运行期观察诊断；需求验收使用结构化 `RequirementValidationItem`；参数定义约束校验留给 P8-02；
5. 多补充层冲突优先标记 `SupplementConflict`（不自行裁决）。

## 2. 结果协议

`EvaluationRunResult` 新增：

```text
Validation: EvaluationValidationResult
```

```text
EvaluationValidationResult
  Status: Valid | NeedsManualReview | Invalid
  RequiresManualReview: bool
  Items: IReadOnlyList<RequirementValidationItem>
```

```text
RequirementValidationItem
  GroupKey / ParamName
  MissingPolicy / IsRequired
  Status: RequirementValidationStatus
  MissingReason: RequirementMissingReason
  Source: RequirementValueSource
  Value
  SourceLayerKey / RuleSetReference
  RequiresManualReview
  Message
```

### 2.1 需求验收状态

- `SatisfiedByInput`：由 `EvaluationRequest.Inputs` 满足；
- `SatisfiedByRule`：由规则层产出满足；
- `SatisfiedBySupplementRule`：由匹配的绑定补充规则层产出满足；
- `FilledByDefault`：`UseDefault` 正常补默认值；
- `FallbackDefaultApplied`：规则失败/Unknown/必填赋值跳过时用默认值兜底；
- `MissingRequired`：必填需求缺失；
- `FailedValidation`：`FailValidation` 策略缺失；
- `NotApplicable`：参数级 N/A 终态；
- `SupplementConflict`：多个补充规则层产出同名参数且值不同；
- `OptionalNotProduced`：可选需求未产出。

### 2.2 缺失原因

`None / InputNotProvided / NoRuleProduced / RuleExecutionFailed / ConditionUnknown / RequiredAssignmentSkipped / SupplementBindingMissing / SupplementLayerNotInPlan / SupplementLayerNotMatched / SupplementLayerFailed / SupplementConditionUnknown / SupplementProducedButOverridden / SupplementPreferenceNotFound / SupplementConflict / DefaultApplied / NotApplicable`

其中：
- 规则缺失原因根据 `LayerExecutionTrace.RuleTraces` 的 `ReasonCode` 与 `Warnings` 判定（不要求解析自由文本作为主判断，但对必填赋值跳过使用 Core 警告中的参数名与 skipped 关键字）；
- `RuleExecutionFailed` / `ConditionUnknown` / `RequiredAssignmentSkipped` 会触发 `UseDefault` 兜底并标记人工裁定。

## 3. 验收流程

在所有层执行完成并写入参数级 N/A 后：

1. 遍历 `EvaluationPlanSnapshot.Requirements`（参数级 N/A 需求保留，`IsNotApplicable=true`）；
2. 若 `IsNotApplicable` → `NotApplicable`（`Source=NotApplicable`，值 `"N/A"`，无需裁定）；
3. `UseSupplementRule` 进入专用严格校验分支（见第 4 节）；
4. 其余策略：
   - 已有生成值（非 null）→ `SatisfiedByRule`（默认值产生的值标记 `FilledByDefault`）；
   - 请求输入有非 null 值 → `SatisfiedByInput`（不主动写入 `Parameters`）；
   - 缺失 → 按策略：
     - `UseDefault`：正常/失败兜底补值并写入 `Parameters` 与 `ParameterResolution`（来源 `RequirementDefault`）；
     - `RequireInput`：必填 `MissingRequired` + 人工裁定；可选 `OptionalNotProduced`；
     - `FailValidation`：必填 `FailedValidation` + 人工裁定；可选 `OptionalNotProduced`。

## 4. `UseSupplementRule` 严格语义

- 候选层：`EvaluationPlanSnapshot.Layers` 中 `ScopeType = TestItemStandardBinding` 的层；
- `SourcePreference` 非空时只匹配：
  - `layer.ScopeKey == preference`，或
  - `layer.ScopeKey` 以 `:{preference}` 结尾，或
  - `layer.LayerKey` / `layer.RuleSetReference` 匹配；
- 无绑定补充层 → `SupplementBindingMissing`；
- 有补充层但无匹配 `SourcePreference` → `SupplementPreferenceNotFound`；
- 匹配的补充层产出参数：
  - 多个层产出不同值 → `SupplementConflict` + `RequiresManualReview=true`；
  - 最终来源被其他层覆盖 → `SupplementProducedButOverridden` + 人工裁定；
  - 最终来源为匹配补充层 → `SatisfiedBySupplementRule`（记录 SourceLayerKey / RuleSetReference）；
- 匹配的补充层未产出 → 按对应层 Trace 细分 `SupplementLayerFailed` / `SupplementConditionUnknown` / `SupplementLayerNotMatched`；
- 仅输入或其他规则层提供同名参数不满足 `UseSupplementRule`（严格来源）。

## 5. 测试覆盖

`RuntimeOrchestrationTests` 新增：

- `Orchestrator_ValidatesRequirementsAndAppliesDefaults`：
  - 输入满足、规则产出满足、正常默认值、必填赋值跳过兜底默认值、条件 Unknown 兜底默认值、必填缺失、`FailValidation`、可选未产出；
- `Orchestrator_ValidatesUseSupplementRuleStrictly`：
  - 补充层满足、`SourcePreference` 过滤、多补充层冲突、被后续标准层覆盖、未产出、无绑定与偏好不存在。

当前三个测试工程共 **52** 个测试通过（Domain 21 / Application 12 / Infrastructure 19）。

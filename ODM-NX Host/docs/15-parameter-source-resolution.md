# 15 参数来源优先级与 Sealed 裁决（P8-03）

> 状态：**已实现（2026-12-25）**。采用“贡献层/需求层 sealed + 范围/层级 SourcePriority + 需求级 SourcePrecedence + 运行时候选裁决”的语义，Core 不参与。

## 1. 语义

- `Sealed` 是单参数语义，不是整层 sealing；
- 只有该层实际产出参数时，sealed 才生效；
- sealed 值可被后续层读取，但不可被覆盖；
- 不向依赖参数继承；
- 来源优先级独立于 DAG 执行 `Stage`。

## 2. 当前实现范围

### 2.1 声明入口

- **贡献层**：`StandardParameterContribution.IsSealed`（Standard / StandardFamily / ProcedureProfile 共用），配置入口 `Set*ContributionCommand.IsSealed`；
- **需求层**：`TestItemParameterRequirement.IsSealed` + `SourcePrecedence`（`IReadOnlyList<ParameterSourceKind>`，从高到低），配置入口 `SetTestItemRequirementCommand` / `SetBindingRequirementCommand`；
- **范围/层级优先级**：`Standard` / `StandardFamily` / `ProcedureProfile.SourcePriority`（可选，越大越优先，null 使用类别默认值）；
- 持久化与迁移：
  - `AddParameterContributionSealed`：三张贡献表新增 `is_sealed`；
  - `AddRequirementSealedAndSourcePriority`：需求表/绑定额外需求表新增 `is_sealed`、`source_precedence` JSON；三个作用域聚合表新增 `source_priority`。

### 2.1.1 需求级 `SourcePrecedence`

`ParameterSourceKind`：`RequestInput / ControlRule / BuyerManualOverride / BuyerPackageRule / StandardRule / SupplementRule / RequirementDefault`。

- 配置后按列表顺序从高到低为候选来源赋优先级；未配置时使用下文默认优先级；
- 需求级 `IsSealed = true` 时，该参数由规则层产出的候选均按 sealed 处理；
- 多个有效需求对同一参数配置不同 `SourcePrecedence` 时，当前按需求计划顺序首个生效。

### 2.2 运行时基础来源优先级

`HostParameterSourcePriorities`（数值越大越优先）：

| 来源 | 优先级 |
|---|---:|
| RequestInput | 1000 |
| ControlRule | 900 |
| BuyerManualOverride | 800 |
| BuyerPackageRule | 700 |
| StandardRule / 能力提供者 | 500 |
| SupplementRule | 400 |
| RequirementDefault | 100 |

### 2.3 候选裁决规则

每层输出进入候选裁决（不再直接按执行顺序覆盖）：

1. `Sealed` 候选优先于普通候选；
2. 两个 `Sealed` 候选值不同：
   - 来源优先级高者胜出；
   - 同优先级 → 保留后到候选并记录 `PARAM_SOURCE_SEALED_SAME_PRIORITY_CONFLICT`，进入人工裁定；
3. 普通候选值不同：
   - 来源优先级高者胜出；
   - 同优先级 → 后到候选并记录 `PARAM_SOURCE_SAME_PRIORITY_CONFLICT`，进入人工裁定；
4. 值相同 → 去重，不产生冲突；
5. `Sealed` 候选与请求 `Inputs` 值不同：
   - 保留 sealed 值，条件上下文也不再被 Input 覆盖；
   - 记录 `PARAM_SOURCE_SEALED_INPUT_CONFLICT`，进入人工裁定；
6. 低优先级普通候选写入 sealed 参数 → 被拒绝并记录 `RejectionReason = SEALED_PROTECTED`。

候选链记录在 `ParameterResolution`：

- `IsSealed` / `IsSelected` / `RejectionReason` / `SourcePriority`；
- 需求验收只看 `IsSelected = true` 的最后一条；补充规则冲突仍可读取全部候选。

`EvaluationValidationResult.SourceConflicts` 输出结构化来源冲突；存在冲突时 `Status = NeedsManualReview`。

## 3. 已覆盖示例

`CapabilityProviderResolutionTests` 覆盖：

- 主测试标准 `PillingGrade` sealed，BuyerManual 尝试覆盖被拒绝，最终结果保持 sealed 值；
- sealed `PillingGrade` 与请求输入不同 → 保留 sealed 值 + 人工裁定 `PARAM_SOURCE_SEALED_INPUT_CONFLICT`；
- 两个 Standard 层同优先级同参数 sealed 不同值 → 保留后到候选 + 人工裁定 `PARAM_SOURCE_SEALED_SAME_PRIORITY_CONFLICT`；
- 需求级 `Sealed` 在贡献未 sealed 时同样生效并与外部 Input 冲突人工裁定；
- 需求级 `SourcePrecedence` 覆盖默认来源顺序（例如配置 `StandardRule > BuyerManualOverride` 使标准提供者胜过买家覆盖层）；
- 作用域 `SourcePriority` 更高的 sealed 标准层胜出且不产生冲突；
- 既有 P8-01 补充规则严格校验与多补充层冲突行为保持通过。

## 4. 明确后续可扩展点

- 规则级原子拒绝：某动作写 sealed 参数被拒绝时，同规则其他动作目前仍可产出（已有候选链记录）；
- N/A 与 sealed 的优先级交互目前保持 N/A 作为参数应用性终态；
- Requirement 级多来源配置冲突的合并策略目前为计划顺序首个生效。

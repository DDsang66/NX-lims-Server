# 10 P8-02 参数定义约束校验

对应阶段：**Phase 8 / P8-02（已确认并实现）**。
对应代码：

- Contracts：`src/OdmNx.Host.Application/Contracts/RuntimeContracts.cs`
- Orchestration：`src/OdmNx.Host.Application/Orchestration/EvaluationOrchestrator.cs`
- 测试：`tests/OdmNx.Host.Infrastructure.Tests/RuntimeOrchestrationTests.cs`

本条目属于**运行时内部校验能力补齐 + 中性结果协议增量扩展**；不涉及旧宿主适配/外部包装，不新增数据库表。

## 1. 已确认决策

1. **只校验最终生成参数**：
   - 校验 `Parameters` 中由规则层/控制层/需求默认值写入的最终结果；
   - 不校验 `EvaluationRequest.Inputs` 输入条件（输入条件不是 `ParamDefinition` 的生成参数）；
   - 参数级 N/A 写入的 `"N/A"` 跳过类型/允许值/精度校验；
   - 未主动将输入参数复制/写入 `Parameters`。
2. 未知 `ParamDefinition`：
   - 生成 `ParameterValidationItem`，状态 `DefinitionNotFound`；
   - `RequiresManualReview = true`，总体 `ValidationStatus.NeedsManualReview`；
   - 不静默忽略、不直接失败。
3. 类型允许安全转换（如数字字符串 `"5"` 视为 `Number` 兼容、`"TRUE"` 视为 `Boolean` 兼容、日期字符串可解析为 `Date` 兼容），但**不修改最终 `Parameters` 中的原始值**；无法安全转换标记 `TypeMismatch`。
4. `Precision` 只标记不自动四舍五入：超过精度标记 `PrecisionExceeded` 并转人工 check，值保持不变。
5. `AllowedValues` 比较：字符串忽略大小写；数字按数值比较；布尔按布尔值；其他类型按规范化/序列化值比较。
6. 结果输出全部最终生成参数记录（含 `Valid`）。
7. 所有参数校验问题进入人工 check，不抛异常；`ValidationStatus.Invalid` 仍保留但本条目不使用。

## 2. 结果协议

`EvaluationValidationResult` 新增：

```text
ParameterValidations: IReadOnlyList<ParameterValidationItem>
```

```text
ParameterValidationItem
  ParamName
  Status: Valid | DefinitionNotFound | DefinitionInactive
        | TypeMismatch | AllowedValueViolation | PrecisionExceeded
  Value
  ExpectedType: ParamValueType?
  ActualType: string?
  ExpectedAllowedValues: IReadOnlyList<object?>?
  ExpectedPrecision: int?
  SourceLayerKey
  RuleSetReference
  RequiresManualReview
  ReasonCode: PARAM_DEFINITION_NOT_FOUND | PARAM_DEFINITION_INACTIVE
            | PARAM_TYPE_MISMATCH | PARAM_ALLOWED_VALUE_VIOLATION
            | PARAM_PRECISION_EXCEEDED
  Message
```

说明：
- `DefinitionInactive` 用于参数定义存在但非 `Active` 状态；与未知定义一样需要人工裁定；
- 任何参数校验项 `RequiresManualReview=true` 时，总体 `Validation.Status = NeedsManualReview`、`RequiresManualReview = true`；
- 每条记录保留 `SourceLayerKey` / `RuleSetReference`（若来源于默认值则为 `RequirementDefault`）。

## 3. 校验流程

在 P8-01 需求验收之后、默认值补全之后执行：

1. 遍历排序后的最终 `Parameters`；
2. 跳过“来源为 `ApplicabilityPolicy` 且值为 `"N/A"`”的参数；
3. 按 `ParamName` 查询 `IParamDefinitionRepository`；
4. 依次检查：
   - 定义是否存在（`DefinitionNotFound`）
   - 定义是否 Active（`DefinitionInactive`）
   - 类型兼容/安全转换（`TypeMismatch`）
   - 允许值（`AllowedValueViolation`）
   - `Number` 精度（`PrecisionExceeded`）
5. 全部通过记录 `Valid`，否则记录首个失败状态并标记人工裁定。

类型兼容规则（校验归一化，不改原值）：
- `String`：仅字符串；
- `Number`：数值类型或可解析十进制字符串；
- `Boolean`：`bool` 或 `true/false` 字符串（忽略大小写）；
- `Date`：`DateTime` / `DateTimeOffset` / `DateOnly` 或可解析日期字符串；
- `List`：非字符串的 `IEnumerable`；
- `Object`：任意非 null 值。

精度判断对 `decimal` 去除尾随零后的小数位数进行比较（例如 `1.500` 视为 scale 1）。

## 4. 外部协议影响

- 不是外部包装/Adapter，不依赖旧宿主；
- `ParameterValidations` 为 `EvaluationRunResult.Validation` 的增量字段，外部调用方/manual check UI 可读取；
- 后续 P8-07 JSON Schema 需同步该字段；
- 若启用 P8-06 运行记录持久化，该字段随之保存。

## 5. 测试覆盖

`Orchestrator_ValidatesGeneratedParametersAgainstDefinitions`：

- 有效字符串（允许值忽略大小写）；
- 有效数字（含精度通过）；
- `"42"` 安全转换为 Number 但最终值仍为字符串；
- `"TRUE"` 安全转换为 Boolean；
- 小数精度超限标记 `PrecisionExceeded` 且不改值；
- `AllowedValues` 不匹配；
- 类型不兼容；
- 未知定义 `DefinitionNotFound`；
- 非 Active 定义 `DefinitionInactive`；
- 需求默认值纳入参数校验（来源 `RequirementDefault`）；
- 参数级 N/A 跳过校验并保留 P8-01 需求验收记录。

当前三个测试工程共 **53** 个测试通过（Domain 21 / Application 12 / Infrastructure 20）。

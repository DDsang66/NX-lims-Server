# 22 P8-12 N/A 输出统一与适用性覆盖授权协议

对应阶段：**Phase 8 / P8-12（已确认并实现）**。
相关文档：`docs/06-runtime-orchestration.md`、`docs/07-runtime-orchestration-implementation.md`、`docs/08-phase8-candidate-backlog.md`、`docs/18-host-exchange-protocol.md`、`docs/20-evaluation-input-contract.md`。

## 1. 已确认语义

1. **授权端口 + 调用方断言兼容**
   - 新增中性端口 `IApplicabilityOverrideAuthorizer`（`AuthorizeAsync(ApplicabilityOverrideAuthorizationContext)`）。
   - 注册授权端口时，Host 以端口结论为准，**不再信任请求体里的 `IsAuthorized`**；端口拒绝或调用失败时，强制覆盖不生效并记录 `APPLICABILITY_OVERRIDE_UNAUTHORIZED` 诊断。
   - 未注册端口时使用默认调用方断言模式（`CallerAssertionApplicabilityOverrideAuthorizer`）：要求 `IsAuthorized=true` 且 `AuthorizationReference` 非空，仅适用于进程内受信组合根；外部 HTTP/独立调用方应注册真实授权实现。
   - 端口返回的 `AuthorizationReference` 优先于指令中的引用；缺失时回退指令引用。

2. **审计字段**
   - `ApplicabilityDecision` 与外部交换结果中的 `applicabilityDecision` 增加可选字段：
     - `authorizedBy`
     - `authorizationMethod`（如 `CallerAssertion` / `AuthorizationPort`）
     - `authorizedAtUtc`
   - 保留原有 `authorizationReference`、`overrideReasonCode`、`overrideReasonText`、`overriddenDecision`。
   - 交换协议 v1 内新增可选字段，向后兼容；审计信息随 `evaluation_runs.result_json` 保存，不建表/不新增列。

3. **N/A 输出统一**
   - 作用域级 N/A 用 `Outcome + ApplicabilityDecisions` 表达；能定位到具体参数/需求的 N/A 统一写 `"N/A"` 到 `Parameters`，并保留结构化决策与验收项。
   - 具体规则：
     | N/A 目标 | `Parameters` | `Validation` | 计划/执行 |
     |---|---|---|---|
     | Parameter | 写入 `"N/A"` | `NotApplicable`，不要求人工评审 | 需求保留 `IsNotApplicable` |
     | RequirementGroup | 该组声明的需求参数全部写入 `"N/A"` | 组内需求均显示 `NotApplicable` | 跳过组激活/能力槽位解析，不执行组相关规则（即使激活条件不成立也按 N/A 处理） |
     | Standard | 不自动合成 `"N/A"` | 按现有需求验收处理 | 排除标准层与绑定；维持 `NotApplicable` / `PartiallyNotApplicable` |
     | TestItem | 不自动合成 `"N/A"` | 保持空验收 | `Outcome=NotApplicable`、`Plan=null`、不执行规则 |
   - N/A 字面量在所有规则层执行完成后统一写入，显式 N/A 优先于规则产出。
   - P8-02 继续跳过 `"N/A"` 参数校验；`ParameterResolution` 来源保持 `ApplicabilityPolicy`。

4. **适用性策略作用域扩展**
   - 新增加载 `BuyerPackageItem`（ScopeKey 复用 `"{PackageId}:{PackageLineId ?? "*"}"`）与 `TestItemStandardBinding`（ScopeKey 复用 `"{TestItemId}:{StandardId 或 StandardFamilyId}"`）。
   - `TestItemStandardBinding` 作用域策略在 `TargetType=Standard` 且目标键为空时，可从 ScopeKey 后缀推断当前选中的标准/标准族。
   - 不新增 `RequirementGroup` 策略作用域（需求组已作为 `ApplicabilityTargetType.RequirementGroup` 在现有作用域下定位）；`ProcedureProfile` 作用域本轮不扩展。
   - `EvaluationInputContractService` 同步收集两种新作用域的适用性策略条件字段，保持输入契约与实际运行配置一致。

5. **覆盖方向与优先级**
   - 仅支持 `ForceApplicable`（把 N/A 覆盖为适用）；`ForceApplicable=false` 仍作为无效指令记录 `APPLICABILITY_OVERRIDE_TARGET_INVALID`。
   - TestItem N/A 优先：TestItem 不适用时必须显式覆盖 TestItem 本身，标准级强制适用不会隐式提升 TestItem。
   - Outcome 顺序保持不变：TestItem N/A → `NotApplicable`；全部标准 N/A → `NotApplicable`；部分标准 N/A → `PartiallyNotApplicable`；无剩余 N/A 且存在强制适用 → `ForcedCompleted`；否则 `Completed`。
   - 普通买家 N/A 与标准 N/A 沿用同一决策模型，通过 `SourceScopeType / SourceScopeKey / PolicyKey` 区分来源与展示。

## 2. 代码落点

| 文件 | 说明 |
|---|---|
| `src/OdmNx.Host.Application/Contracts/ApplicabilityAuthorizationContracts.cs` | 授权上下文与授权结论（`ApplicabilityOverrideAuthorization`） |
| `src/OdmNx.Host.Application/Interfaces/IApplicabilityOverrideAuthorizer.cs` | 中性授权端口 |
| `src/OdmNx.Host.Application/Services/CallerAssertionApplicabilityOverrideAuthorizer.cs` | 默认调用方断言授权实现（要求非空授权引用） |
| `src/OdmNx.Host.Application/Contracts/RuntimeContracts.cs` | `ApplicabilityDecision` 增加可选审计字段 |
| `src/OdmNx.Host.Application/Orchestration/ApplicabilityResolver.cs` | 授权端口/断言解析、审计字段、`BuyerPackageItem` / `TestItemStandardBinding` 策略作用域 |
| `src/OdmNx.Host.Application/Orchestration/EvaluationPlanResolver.cs` | 需求组 N/A 展开为组内需求的 `IsNotApplicable`，跳过组激活与能力槽位解析 |
| `src/OdmNx.Host.Application/Orchestration/EvaluationOrchestrator.cs` | N/A 参数统一收敛：参数决策 + 计划中 `IsNotApplicable` 需求均写 `"N/A"`，主运行与回放共用 |
| `src/OdmNx.Host.Application/Exchange/EvaluationExchangeDtos.cs` | 外部 `applicabilityDecision` 增加可选审计字段 |
| `src/OdmNx.Host.Application/Exchange/EvaluationExchangeMapper.cs` | 审计字段投影 |
| `src/OdmNx.Host.Application/Services/EvaluationInputContractService.cs` | 输入契约收集新策略作用域条件字段 |
| `src/OdmNx.Host.Application/Extensions/HostApplicationServiceCollectionExtensions.cs` | 注册默认 `IApplicabilityOverrideAuthorizer` |
| `contracts/host-evaluation-exchange.v1.schema.json` | `applicabilityDecision` 增加可选审计字段 |
| `tests/OdmNx.Host.Infrastructure.Tests/ApplicabilityNaAndAuthorizationTests.cs` | 授权端口、审计字段、端口拒绝、调用方断言引用校验、两个新策略作用域 |
| `tests/OdmNx.Host.Infrastructure.Tests/RuntimeOrchestrationTests.cs` | 需求组 N/A 输出更新为组内需求 `"N/A"` + 验收项 |
| `tests/OdmNx.Host.Infrastructure.Tests/EvaluationInputContractTests.cs` | 输入契约覆盖新策略作用域条件字段 |

## 3. 行为示例

### 3.1 授权端口覆盖

```text
ApplicabilityPolicy(TestItem: ITEM-AUTH, Target=Parameter ParamA, Outcome=NotApplicable, condition Feature == true)
ApplicabilityOverrideDirective(Target=Parameter ParamA, ForceApplicable=true, IsAuthorized=false, AuthorizationReference="REQ-1")
IApplicabilityOverrideAuthorizer → IsAuthorized=true, AuthorizationReference="AUTH-PORT-9", AuthorizedBy="qa.lead"
```

结果：

- `ApplicabilityDecisions` 中 `ParamA` 为 `ForcedApplicable`，`OverriddenDecision` 保留原 `NotApplicable`；
- `authorizationReference = "AUTH-PORT-9"`、`authorizedBy = "qa.lead"`、`authorizationMethod = "AuthorizationPort"`、`authorizedAtUtc` 有值；
- 外部交换投影与 JSON 保留相同审计字段。

### 3.2 端口拒绝

即使请求携带 `IsAuthorized=true`，端口返回 `IsAuthorized=false` 时：

- 覆盖不生效，原 N/A 保留，`Parameters["ParamA"] = "N/A"`；
- `Diagnostics` 记录 `APPLICABILITY_OVERRIDE_UNAUTHORIZED`（包含拒绝原因）。

### 3.3 需求组 N/A

`RequirementGroup` N/A 现在会把该组声明的需求参数全部写入 `Parameters["..."] = "N/A"`，`Plan.Requirements` 与 `Validation.Items` 均保留 `IsNotApplicable/NotApplicable` 结构化记录，不再整组静默消失。

## 4. 边界核对

- **Core 零改动**：AST、三态逻辑、求值语义未变。
- **Host 中性边界**：授权端口与上下文只使用 `EvaluationRequest`、`ApplicabilityOverrideDirective`、目标键；不引入 `CheckListItem/Order/TestPoint/角色模型`。
- **协议兼容**：exchange v1 仅增加可选字段，`contractVersion` 保持 `1.0`；批量协议复用 Exchange `result`，自动携带审计字段。
- **数据库零迁移**：`BuyerPackageItem` / `TestItemStandardBinding` 已存在于 `RuleSetScopeType` 并以字符串列保存；审计字段在 `result_json` 内。
- **回放确定性**：`ReplayAsync` 复用保存的 `ApplicabilityDecisions`（含审计字段）与计划，不在回放时重新授权；回放时同样按保存计划的 `IsNotApplicable` 需求写 `"N/A"`。
- **旧宿主适配器**：不构造 `ApplicabilityOverrides`，无需修改旧业务端口；默认授权实现保持进程内兼容。

## 5. 测试

当前四个测试工程共 **105** 个测试通过（Domain 24 / Authoring 6 / Application 12 / Infrastructure 63）。

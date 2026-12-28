# 20 计算输入契约（Condition Context Contract）

> 状态：**已实现（2026-12-25）**。Host 向外暴露只读“计算需要哪些 Condition Context 字段”的元数据契约；它是**由内向外**的输入描述，不改变 `EvaluationRequest.Inputs` 的运行期语义，也不做运行期完整性强校验。
>
> 运行时自动解析套餐/控制层/需求组并反推待填写字段的增强契约见 `docs/31-runtime-input-contract.md`（接口 `POST /api/odm-nx/input-contract/runtime`）；前端界面通知见 `docs/32-frontend-change-notice-runtime-input-contract.md`。

## 1. 目标

外部 Web 宿主/ODM/调试工具在调用 P8-07 运行协议前，可以知道：

- 本次 `TestItem + Standard + Buyer + Package/Capability` 上下文下，规则条件/需求/策略会引用哪些字段；
- 哪些字段需要外部填写（`ExternalInput`）；
- 哪些字段由 Host 注入（`HostInjected`，如 `Manual.SelectedPackage.*` / `MenuName`）；
- 哪些字段由控制策略产出（`PolicyDerived`，如 `Mode`）；
- 哪些字段由规则层/贡献产出（`LayerOutput`，如 `WashCycles`、`PillingGrade`）；
- 字段的数据类型、允许值、精度、显示名、缺失策略、默认值、所属需求组与引用来源；
- 条件化需求组及其激活条件、条件输入字段；
- 配置侧缺口（例如条件引用了未在 `ParamDefinition` 声明的外部字段）。

## 2. 非目标 / 边界

- 不把外部 Web 宿主类型（CheckListItem/Order/TestPoint/UI 控件）带入 Host；
- 不要求运行请求 `Inputs` 必须包含契约中所有字段；
- 不在交换后做强完整性拒绝；缺失仍由 Host 内部：
  - P8-01 需求缺失策略（RequireInput / UseDefault / UseSupplementRule / FailValidation）；
  - 规则条件 Unknown、Diagnostics、RuleTrace；
  - P8-02 参数定义约束校验与人工裁定
  处理；
- 外部 UI 如何展示、翻译、推荐、绑定控件由接入端决定。

## 3. 接口与 DTO

- 服务端口：`IEvaluationInputContractService.GetAsync(EvaluationInputContractRequestV1, CancellationToken)`
- 实现：`EvaluationInputContractService`（Application 层，只读分析配置与规则集 AST）
- DTO：`EvaluationInputContractRequestV1` / `EvaluationInputContractV1` / `EvaluationInputFieldV1` / `EvaluationInputRequirementGroupV1`
- JSON 编解码：`EvaluationInputContractJson`（`SerializeRequest/DeserializeRequest/SerializeSuccess/DeserializeSuccess/SerializeError/DeserializeError`）
- Schema：`contracts/host-evaluation-input-contract.v1.schema.json`
- `contractVersion = "1.0"`

请求 DTO：

```json
{
  "contractVersion": "1.0",
  "testItemId": "PILLING",
  "standardIds": ["ISO-12945-2"],
  "buyerId": "SFL_NGB_10001",
  "packageSelections": [],
  "capabilitySelections": []
}
```

响应（成功信封）：

```json
{
  "contractVersion": "1.0",
  "success": true,
  "data": {
    "contractVersion": "1.0",
    "testItemId": "PILLING",
    "buyerId": "SFL_NGB_10001",
    "standardIds": ["ISO-12945-2"],
    "ruleSetReferences": ["Standard:ISO-12945-2@1.0.0"],
    "fields": [
      {
        "path": "FiberContent",
        "source": "ExternalInput",
        "valueType": "List",
        "required": false,
        "conditionallyRequired": true,
        "usedBy": ["RuleSet:Standard:ISO-12945-2@1.0.0"],
        "producedBy": []
      }
    ],
    "requirementGroups": [],
    "diagnostics": []
  }
}
```

## 4. 字段来源分类

| Source | 含义 | 外部是否需填写 |
|---|---|---|
| `ExternalInput` | 规则条件/需求/贡献 RequiredInputs 引用的外部输入 | 是（按 Required/ConditionallyRequired 提示） |
| `HostInjected` | Host 自动注入的 `Manual.*` / `MenuName` 等上下文 | 否 |
| `PolicyDerived` | 控制策略规则产出（如 `Mode`） | 否 |
| `LayerOutput` | 标准/能力提供者/规则层/贡献产出（如 `WashCycles`、`PillingGrade`） | 否 |

分类顺序：

1. `MenuName` / `Manual.*` → `HostInjected`
2. 有任何 RequirementPolicy/控制策略动作产出 → `PolicyDerived`
3. 有规则动作或参数贡献产出 → `LayerOutput`
4. 其他 → `ExternalInput`

`CapabilityProvider.*` 内部保留控制键不会作为输入契约字段暴露。

## 5. 收集来源

`EvaluationInputContractService` 汇总：

- TestItem 需求组、激活条件、参数需求；
- RequirementPolicy（Global / TestItem / Buyer + BuyerManual RequirementPolicy）规则集动作；
- Standard / StandardFamily（本次选择）及其贡献、规则集；ProcedureProfile/标准能力提供者（按需求能力与显式选择）；
- BuyerManual OverrideRuleSet 及 TargetParameters；
- Package 选择行的 RuleSetRef / CapabilityBindings；
- TestItemStandardBinding 补充规则集、额外需求、CapabilityBindings；
- ApplicabilityPolicy 条件字段（Global / TestItem / Buyer / Standard / StandardFamily，以及本次显式套餐行对应的 BuyerPackageItem、本次匹配绑定的 TestItemStandardBinding）；
- 规则集 AST 中的条件字段与动作值字段（通过 `ConditionFieldPathExtractor` 遍历 Core AST；`filter/map/any/all/count` 的 item 变量会归一化为集合路径，例如 `FiberContent.Category`）。

## 6. 诊断

`HostInputContractDiagnosticCodes`：

- `INPUT_CONTRACT_FIELD_UNDECLARED`：外部字段没有对应的 `ParamDefinition`（仍返回字段路径，不阻断）；
- `INPUT_CONTRACT_RULESET_NOT_FOUND`：引用规则集发布不存在；
- `INPUT_CONTRACT_RULESET_INVALID`：规则集 JSON 无法解析；
- `INPUT_CONTRACT_GROUP_CONDITION_INVALID`：需求组激活条件 JSON 无法解析；
- `INPUT_CONTRACT_APPLICABILITY_CONDITION_INVALID`：适用性策略条件 JSON 无法解析；
- `INPUT_CONTRACT_CAPABILITY_PROVIDER_NOT_FOUND`：显式能力提供者引用不存在。

## 7. 测试

`EvaluationInputContractTests` 覆盖：

- 外部输入、嵌套字段（`FiberContent.Category`/`.Percent`）、Host 注入、策略产出、层产出分类；
- 需求组激活条件输入与资格字段；
- 贡献 RequiredInputs（如 `WashTemperature`）标记 Required；
- 未声明外部字段 Warning；
- 请求版本/不存在实体验证；
- 输入契约请求/成功/错误 JSON 往返。

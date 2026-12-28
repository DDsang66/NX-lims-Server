# 31 运行时输入契约（Runtime Input Contract）

> 状态：**已实现（2026-12-28）**。在静态输入契约（`docs/20-evaluation-input-contract.md`）之上，只读试算套餐选择 / 适用性 / 控制层 / 需求组激活，返回当前仍需填写的字段与待选择项；不写运行记录，不修改配置。

## 1. 目标

旧架构通过 `ParamStructure` 配置告诉前端需要填写哪些字段；新 Host 改为由配置与规则自动推导：

- 输入 `testItemId / standardIds / buyerId`（可带部分已填 `inputs`）；
- 自动按买家策略选择套餐；
- 计算适用性并执行控制层（需求策略）；
- 计算需求组激活状态与所需能力；
- 复用静态输入契约 + 运行时上下文，输出：
  - 当前仍需填写的 `ExternalInput` 字段（`NeedsInput = true`）；
  - 嵌套字段归并到根字段的 `InputPath`；
  - 已由 `inputs` 或 `BuyerId → BuyerCode` 自动映射提供的字段；
  - 套餐/能力提供者需要前端选择时的候选选项。

全程无副作用：不写 `EvaluationRun`，不改配置。

## 2. 接口

- 服务端口：`IRuntimeInputContractService.GetAsync(RuntimeInputContractRequestV1, CancellationToken)`
- 实现：`RuntimeInputContractService`（Application 层）
- JSON 编解码：`RuntimeInputContractJson`
- HTTP：`POST /api/odm-nx/input-contract/runtime`
- Schema：`contracts/host-runtime-input-contract.v1.schema.json`
- `contractVersion = "1.0"`

请求：

```json
{
  "contractVersion": "1.0",
  "testItemId": "PFO_008",
  "standardIds": ["SFL_NB_CFT_10004"],
  "buyerId": "SFL_NGB_10001",
  "inputs": {
    "WashRequired": true
  },
  "packageSelections": [],
  "capabilitySelections": []
}
```

说明：

- `buyerId` 与 `Buyer.Code` 一致；若 `inputs` 没传 `BuyerCode`，Host 在构造 Condition Context 时自动注入 `BuyerCode = buyerId`。
- `inputs` 为已填写的字段值，用于试算与判断 `Provided`。
- `packageSelections` 为空时按买家 `DefaultPackageSelectionPolicy` 自动选择；多套餐无法裁决时返回选择需求。
- `capabilitySelections` 为空时按现有能力提供者选择链自动选择；冲突时返回选择需求。

## 3. 响应重点

成功信封 `data` 为 `RuntimeInputContractV1`：

- `resolutionStatus`：`Resolved / RequiresSelection / RequiresInput / NotApplicable / Blocked`
- `applicabilityOutcome`：适用性结论（未解析时为 null）
- `packageSelections`：本次解析出的套餐/套餐行（含 `selectedBy`：`BuyerPackageDefault / Explicit / Priority / EquivalentDedupe`）
- `controlOutputs`：控制层试算产出（如 `Mode`）
- `requirementGroups`：每个需求组及 `activationStatus`（`Active / Inactive / Unknown / NotApplicable`）
- `activeRequirementGroups`：已激活需求组 Key 列表
- `fields`：`RuntimeInputFieldV1[]`
  - 在静态字段元数据基础上增加：
    - `inputPath`：前端应填写的字段路径；嵌套路径（如 `FiberContent.Category`）归并到根字段 `FiberContent`
    - `nested`：是否为归并的嵌套路径（UI 只需渲染顶层 `inputPath`）
    - `provided`：当前请求 `inputs` 是否已提供（`BuyerCode` 在传入 `buyerId` 时视为已提供）
    - `needsInput`：`ExternalInput && !nested && !provided && (required || conditionallyRequired)`
- `pendingInputs`：当前待填字段路径（`needsInput` 的 `inputPath` 去重列表）
- `selectionRequirements`：待选择项
  - `kind = PackageSelection`：`options[].value = packageId`，`options[].lineId = lineId`
  - `kind = CapabilityProvider`：`target = capability`，`options[].value = providerReference`
- `diagnostics`：静态契约诊断 + 运行时诊断，新增稳定码：
  - `RUNTIME_CONTRACT_PACKAGE_SELECTION_REQUIRED`
  - `RUNTIME_CONTRACT_CAPABILITY_SELECTION_REQUIRED`
  - `RUNTIME_CONTRACT_RESOLUTION_BLOCKED`
  - `RUNTIME_CONTRACT_CONTROL_LAYER_FAILED`

状态判定顺序：

1. `applicabilityOutcome == NotApplicable` → `NotApplicable`
2. 存在 `selectionRequirements` → `RequiresSelection`
3. `pendingInputs` 非空 → `RequiresInput`
4. 预览编排失败或套餐未解析 → `Blocked`
5. 否则 `Resolved`

## 4. 运行期解析流程

`RuntimeInputContractService.GetAsync`：

1. 校验并加载 TestItem / Standards / Families / Buyer；
2. `PackageSelectionResolver` 解析套餐（显式优先；为空时按买家默认策略自动裁决）；
3. `EvaluationOrchestrator.PreviewPlanAsync` 只读试算：
   - 适用性解析；
   - 控制层执行；
   - 需求组激活与需求展开；
   - 能力提供者选择与计划依赖检查；
4. Preview 失败（如必要输入缺失、能力提供者冲突等）时：
   - 若是无效请求/实体不存在，直接返回失败；
   - 若是 `ConfigurationConflict / MissingProducer / DomainRuleViolation`，进入降级：
     - 自行调用 `IApplicabilityResolver`、`IEvaluationPlanResolver.ResolveControlLayersAsync` 并执行控制层，尽量得到当前控制输出；
     - 对能力提供者冲突，补充 `CapabilityProvider` 选择需求；
     - 继续返回静态字段与诊断（`ResolutionBlocked`）；
5. 调用 `IEvaluationInputContractService.GetAsync`，传入已解析套餐与能力提供者选择，得到当前范围的静态字段；
6. 计算需求组激活状态（Core `IConditionEvaluator` + `RuntimeConditionContextBuilder`）；
7. 映射 `fields` 的 `inputPath / provided / needsInput` 并汇总 `pendingInputs`、状态与诊断。

## 5. Condition Context 补充

`RuntimeConditionContextBuilder.Build` 新增：当 `BuyerCode` 不在请求输入中且 `request.BuyerId` 非空时，注入 `BuyerCode = request.BuyerId`。因此只传 `buyerId` 即可满足规则条件中的 `BuyerCode`，无需调用方重复填写。

## 6. 测试

`RuntimeInputContractTests` 覆盖：

- 仅传 item/standard/buyer：自动选套餐、BuyerCode 视为已提供、暴露待填字段与需求组 Unknown 状态；
- 带完整 inputs：执行控制层、需求组激活、能力提供者唯一候选自动选择、状态 `Resolved`；
- 缺少能力贡献 `RequiredInputs`：Preview 失败时仍通过降级得到控制输出与激活组，并继续暴露缺失字段；
- 多套餐冲突：返回 `PackageSelection` 候选，显式选择后继续；
- 多能力提供者冲突：返回 `CapabilityProvider` 候选，显式选择后 `Resolved`；
- JSON 请求/成功/错误往返。

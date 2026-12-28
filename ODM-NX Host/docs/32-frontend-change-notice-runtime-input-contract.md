# 32 前端变更通知：运行时输入契约页面（Runtime Input Contract）

> 日期：2026-12-28。后端已实现运行时输入契约接口，前端需要新增一个“动态输入引导/运行时输入契约”界面，让用户只选择 TestItem、Standard、Buyer 后，页面自动展示当前需要填写的字段、控制层输出、需求组激活状态与待选择项。

## 1. 接口信息

- Method：`POST`
- Path：`/api/odm-nx/input-contract/runtime`（前端 axios baseURL 体系下对应 `/odm-nx/input-contract/runtime`，与现有 `/odm-nx/input-contract` 同一控制器）
- 协议：`contractVersion = "1.0"`，成功/失败信封与现有 Exchange/InputContract 一致：
  - 成功：`{ contractVersion, success: true, data: RuntimeInputContract }`
  - 失败：`{ contractVersion, success: false, error: { code, message, details[] } }`
- 复用 `evaluationApi` 风格新增：
  ```js
  runtimeInputContract: (payload) =>
    unwrapExchange(request.post('/odm-nx/input-contract/runtime', payload))
  ```

请求：

```json
{
  "contractVersion": "1.0",
  "testItemId": "PFO_008",
  "standardIds": ["SFL_NB_CFT_10004"],
  "buyerId": "SFL_NGB_10001",
  "inputs": {
    "WashRequired": true,
    "FiberContent": [{ "Category": "Plant", "Percent": 100 }]
  },
  "packageSelections": [],
  "capabilitySelections": []
}
```

- `testItemId` 必填；`standardIds` 可空数组。
- `buyerId` 对应买家 Id/Code；可不传（无买家场景）。
- `inputs` 是用户已经填写的字段值，第二次及以后请求带回。
- `packageSelections` / `capabilitySelections` 初始为空由后端自动解析；用户在待选择项中选择后填入再请求。

## 2. 响应结构（前端可用 TypeScript 描述）

```ts
type ResolutionStatus = 'Resolved' | 'RequiresSelection' | 'RequiresInput' | 'NotApplicable' | 'Blocked'

type RuntimeInputField = {
  path: string
  inputPath: string
  nested: boolean
  source: 'ExternalInput' | 'HostInjected' | 'PolicyDerived' | 'LayerOutput'
  valueType?: 'String' | 'Number' | 'Boolean' | 'Date' | 'List' | 'Object' | null
  displayName?: string | null
  description?: string | null
  unit?: string | null
  allowedValues?: any[] | null
  precision?: number | null
  required: boolean
  conditionallyRequired: boolean
  provided: boolean
  needsInput: boolean
  missingPolicy?: 'RequireInput' | 'UseSupplementRule' | 'UseDefault' | 'FailValidation' | null
  defaultValue?: any
  requirementGroups: string[]
  usedBy: string[]
  producedBy: string[]
}

type RequirementGroup = {
  groupKey: string
  displayName?: string | null
  role: 'Result' | 'Preparation' | 'Input' | 'Other'
  activationStatus: 'Active' | 'Inactive' | 'Unknown' | 'NotApplicable'
  activationConditionJson?: string | null
  conditionInputs: string[]
  requirementParams: string[]
  requiredCapabilities: string[]
}

type SelectionRequirement = {
  kind: 'PackageSelection' | 'CapabilityProvider'
  target?: string | null
  message: string
  options: { value: string; lineId?: string | null; label?: string | null }[]
}

type RuntimeInputContract = {
  contractVersion: string
  testItemId: string
  buyerId?: string | null
  standardIds: string[]
  resolutionStatus: ResolutionStatus
  applicabilityOutcome?: 'Completed' | 'ForcedCompleted' | 'PartiallyNotApplicable' | 'NotApplicable' | null
  ruleSetReferences: string[]
  packageSelections: {
    packageId: string
    packageVersion?: string | null
    packageLineId?: string | null
    menuName?: string | null
    ruleSetRef?: string | null
    priority?: number | null
    isDefault: boolean
    selectedBy: string
    testItemId?: string | null
  }[]
  controlOutputs: Record<string, any>
  activeRequirementGroups: string[]
  requirementGroups: RequirementGroup[]
  fields: RuntimeInputField[]
  pendingInputs: string[]
  selectionRequirements: SelectionRequirement[]
  diagnostics: { code: string; message: string; target?: string | null }[]
}
```

## 3. 建议页面交互

建议页面名称：**运行时输入契约（Runtime Input Contract）**，放在 ODM-NX 菜单的求值区（例如 Evaluation 下新增子页面，或 Tools 之外单独入口）。

### 3.1 初始化区

- TestItem 下拉（复用 `catalogStore.candidates.testItems`）
- Standard 多选（`catalogStore.candidates.standards`）
- Buyer 下拉（`catalogStore.candidates.buyers`）
- 按钮：`获取运行时契约` / `重新解析` / `清空`
- 可选：显示最近一次 `packageSelections`（自动选中的套餐/套餐行）

### 3.2 待选择项区域

当 `selectionRequirements.length > 0`：

- `kind === 'PackageSelection'`：展示套餐行选项（`value = packageId`、`lineId = lineId`、`label` 用于显示），用户确认后构造 `packageSelections: [{ packageId, lineId }]`，与当前 `inputs` 一起重新调用接口。
- `kind === 'CapabilityProvider'`：展示能力提供者选项（`target = capability`，`value = providerReference`），用户确认后构造 `capabilitySelections: [{ capability: target, providerReference: value }]`，重新调用接口。
- 同时展示 `diagnostics` 中对应提示。

### 3.3 动态填写表单

只渲染 `fields.filter(f => f.needsInput && !f.nested)`，按 `inputPath` 为唯一键渲染控件：

- 输入控件由 `valueType` 决定：
  - `String` → 文本输入（若有 `allowedValues` 可改下拉）
  - `Number` → `el-input-number`（可显示 `unit`）
  - `Boolean` → `el-switch` / 下拉 true/false
  - `List` / `Object` → JSON 编辑器组件（复用 `components/odmNx/JsonEditor.vue`）
  - 无 `valueType` 的字段 → 默认文本输入或 JSON
- 展示 `displayName`（没有则 `path`）、`description`、`required` / `conditionallyRequired` 标签、`unit`。
- 必填字段未填写时禁止提交（仅前端提示，最终仍由 Host 校验）。
- 用户点击“提交填写并继续解析”后：
  - 把当前表单值整理进 `inputs`（嵌套输入按 `inputPath` 作为顶层 key，例如 `FiberContent`）；
  - 保留已选的 `packageSelections` / `capabilitySelections`；
  - 再调用同一接口，直到 `resolutionStatus === 'Resolved'` 或确认阻塞。

### 3.4 结果与辅助信息

- `resolutionStatus` 用 tag 展示：
  - `Resolved` 绿色
  - `RequiresInput` / `RequiresSelection` 蓝色/橙色
  - `NotApplicable` 灰色
  - `Blocked` 红色
- 展示 `controlOutputs`（如 `Mode`）和 `activeRequirementGroups`。
- 需求组表格：`groupKey / displayName / role / activationStatus / conditionInputs / requirementParams / requiredCapabilities`。
- 字段总表（含非待填字段）：`path / inputPath / source / valueType / required / conditionallyRequired / provided / needsInput / usedBy / producedBy`。
- 诊断列表：直接复用 `DiagnosticsList.vue`。
- 可选按钮：把当前 `inputs / packageSelections / capabilitySelections` 带入“求值测试”页面（可先只实现“复制请求 JSON”）。

## 4. 状态与边界

1. **首次请求通常只需三个选择**：`testItemId / standardIds / buyerId`，`inputs` 可为空。
2. `BuyerCode` 不需要用户填写：传入 `buyerId` 后 Host 自动映射，响应中对应字段会显示 `provided = true`、`needsInput = false`。
3. `nested = true` 的字段只是元数据（例如 `FiberContent.Category`），不要单独渲染输入框；按 `inputPath` 归并到根字段。
4. `RequiresSelection` 时优先完成选择，再处理字段输入。
5. `RequiresInput` 时只要求用户填写 `needsInput = true` 的字段；`provided = true` 的字段可折叠展示。
6. `NotApplicable` 时展示提示，无需继续填写。
7. `Blocked` 时展示诊断，通常是配置问题（缺规则集/缺提供者/参数依赖缺失等）。
8. 分轮解析是无状态的：每次带已有 `inputs` 与 selections 重新请求即可；不要依赖前端缓存后端状态。
9. 新增页面文案需同步接入 `ot()` 与 `src/locales/odmNxEn.js` / `odmNxZh.js`，保持中英文切换。

## 5. 验收建议

- 只选 TestItem/Standard/Buyer 点击解析，能看到自动选中的套餐、`controlOutputs` 摘要、需求组状态和至少待填字段列表；
- 填写必填字段后再次解析，`pendingInputs` 减少，最终 `Resolved`；
- `BuyerCode` 不出现在待填列表；
- 多套餐/多能力提供者冲突时出现选择项，选择后应能继续解析；
- 清空/切换 TestItem 等条件时，旧表单值与选择项重置。

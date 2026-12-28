# 30 前端变更通知：Pilling Demo 规则作用域拆分（StandardFamily 通用规则 + Buyer 买家覆盖规则）

> 状态：**变更通知（2026-12-26；后端 Demo Seed 已修正，2026-12-27）**。涉及前端 `NX-lims-Client` ODM-NX 演示数据与展示预期；**接口地址、DTO 字段、两种响应信封、交换协议均不变**。
>
> 相关文档：`docs/12-pilling-cycle-case-walkthrough.md`、`docs/14-capability-provider-selection.md`、`docs/24-host-configuration-shell.md`、`docs/26-frontend-implementation-guide.md`、`docs/27-cycle0-demo-walkthrough.md`。

## 1. 变更背景

当前 Cycle 0 Demo Seed 把 Pilling 规则整体发布在 `StandardFamily:ISO-12945@1.0.0` 下，但 DSL 内容全部带有 `BuyerCode == "SFL_NGB_10001"` 判断和 Woven/Knit 套餐判断，**本质上是买家专用规则**，挂在标准族作用域下语义不干净（而且 Demo 的买家上没有配置 OverrideRuleSet）。

经讨论确认这是 Demo 映射错误，决定拆分为两层：

| 层 | 规则集引用 | 内容 | 对应配置 |
|---|---|---|---|
| 标准族共享规则 | `StandardFamily:ISO-12945@1.0.0`（已有旧数据环境会自动升版为 `1.0.1`，以 Seed 返回为准） | 通用 Pilling 算法（不写 `BuyerCode` 门槛；按套餐/纤维类别计算） | `StandardFamily` 的 `RuleSetRef` 指向当前通用版本 |
| 买家覆盖规则 | `Buyer:SFL_NGB_10001@1.0.0` | 买家专属逻辑（`BuyerCode == "SFL_NGB_10001"` 门槛、Woven Package → 2000） | `Buyer SFL_NGB_10001` 新增 `BuyerManualPolicy`（`OverrideRuleSet`，PolicyKey=`PillingCyclePolicy`）引用该规则集 |

执行顺序与默认来源优先级保持不变：标准族层 Stage 40（`StandardRule`，500），买家 manual 层 Stage 30（`BuyerManualOverride`，800，所以买家覆盖优先）。

> 实现说明：Seed 会检查同作用域下是否已有相同 DSL 源；若已有旧版（如 `StandardFamily:ISO-12945@1.0.0` 旧买家门槛规则），会自动创建并激活下一个补丁版本（`1.0.1`）并把标准族 `RuleSetRef` 切到新版本，旧版本由激活流程自动归档。前端请始终使用 Seed 返回的 `pillingRuleSetReference` / `steps` 展示，不写死版本号。

## 2. 对前端的影响

### 2.1 Demo Seed 页（`DemoSeedPage`）

- Seed 返回的 `steps` 会增加：
  - `RuleSet:ISO-12945` 为 `StandardFamily:ISO-12945@<version>`（新环境 `1.0.0`，已有旧数据环境自动创建 `1.0.1`；DSL 为通用规则）；
  - 新增 `RuleSet:SFL_NGB_10001`（`Buyer:SFL_NGB_10001@1.0.0`：`draft-created` → `published` → `activated`）；
  - 新增 `Buyer:SFL_NGB_10001:manual-policy`（`OverrideRuleSet`，PolicyKey=`PillingCyclePolicy`，引用 `Buyer:SFL_NGB_10001@1.0.0`）；
  - 已有旧数据环境还会出现 `StandardFamily:ISO-12945:ruleset-ref`（`updated` 为最新通用版本引用）。
- 请**不要把步骤名/数量写死在前端**，按返回的 `steps` 动态渲染；原有步骤文案展示逻辑不用改。
- 如果旧环境已跑过上一版 Seed，旧 `StandardFamily:ISO-12945@1.0.0` 已存在（Seed 幂等跳过），需要由后端处理版本/清理策略；前端只需要重新执行 Seed 并按返回步骤与错误提示展示。

### 2.2 Rule Workbench（`RuleWorkbenchPage`）

- 规则发布列表将出现 **两条** 记录：
  - `StandardFamily:ISO-12945@1.0.0`（`ScopeType = StandardFamily`，`ScopeKey = ISO-12945`）；
  - `Buyer:SFL_NGB_10001@1.0.0`（`ScopeType = Buyer`，`ScopeKey = SFL_NGB_10001`）。
- 请确认列表可按作用域筛选/展示两条记录，且能分别进入查看/预览/编辑源；不要假设只有一条 Pilling 规则集。
- Buyer 作用域草稿创建/预览/发布逻辑与现有 StandardFamily 一致，接口无需变化。

### 2.3 Buyers 页（`BuyerPage`）

- `SFL_NGB_10001` 下将出现一条 `ManualPolicies` 记录：
  - `PolicyType = OverrideRuleSet`；
  - `RuleSetRef = "Buyer:SFL_NGB_10001@1.0.0"`；
  - `IsEnabled = true`。
- 请确认 Buyers 页面正常展示 manual policy 的 `PolicyKey / PolicyType / RuleSetRef / IsEnabled / TargetParameters`，不要只展示套餐。

### 2.4 StandardFamily 页（`StandardFamilyPage`）

- `ISO-12945` 的 `RuleSetRef` 仍为 `StandardFamily:ISO-12945@1.0.0`，无需调整字段；
- 其规则内容将不再包含买家门槛条件（改由 Buyer 层负责）。

### 2.5 Evaluation / Run History 展示

- 接口与结果信封不变，但结果里会看到多层：
  - `plan.layers` / `layerExecutions` 同时包含 `StandardFamily:ISO-12945@1.0.0`（Stage 40）和 `Buyer:SFL_NGB_10001@1.0.0`（Stage 30）；
  - `parameterResolutions` 中 `PillingCycle` 的最终选中来源（`isSelected = true`）会是买家覆盖层 `BuyerManual:...`，标准族层记录为候选/被拒绝（`rejectionReason` 可能非空）；
  - `layerExecutions[].ruleTraces` 可能同时出现两层规则 Trace。
- 请确保结果页/来源/Trace 展示**动态按返回数据渲染**，不要假设单一规则层或 `sourceLayerKey` 固定为 `StandardFamily`。
- 期望最终参数不变（`SFL_NGB_10001` 场景）：
  - Woven Package → `PillingCycle = 2000`；
  - Knit Package：Plant 多数 `14400`、Animal 多数 `7200`、Synthetic/ManMade 多数 `10800`；
  - `Mode = "Original-Sample Mode"`（需求默认值）。

### 2.6 无变更部分

- `/api/odm-nx/**` 路由与请求/响应字段不变；
- 配置类 `Result<T>` 信封、Exchange 信封不变；
- 输入契约、批量求值、运行历史/回放/重评估接口不变；
- 参数定义页、测试项页、绑定页、策略页、迁移页无变更。

## 3. 前端验收清单

- [ ] 重新执行 Demo Seed 后，Demo 页能正确展示新增的 Buyer 规则集与 manual policy 步骤（不写死步骤数）；
- [ ] Rule Workbench 列表能看到 `StandardFamily:ISO-12945@1.0.0` 与 `Buyer:SFL_NGB_10001@1.0.0` 两条发布记录；
- [ ] Buyers 页能看到 `SFL_NGB_10001` 的 `OverrideRuleSet` manual policy；
- [ ] Evaluation 页仍能得到与原来一致的 PillingCycle/Mode 结果；
- [ ] Evaluation 结果/来源/Trace 页面能同时展示标准族层与买家层，且 `PillingCycle` 选中来源显示为买家覆盖层；
- [ ] Run History 回放/重评估对新结果正常工作；
- [ ] 前端不出现"只允许一条规则集/只显示标准族来源"的硬编码假设。

## 4. 备注

- 本文为变更预告，后端完成 Demo Seed 修正后按本文联调；具体 Seed 步骤文案以实际接口返回为准。
- 如果演示需要在界面上对比"标准族通用规则 vs 买家覆盖规则"的差异，可在 Rule Workbench 分别打开两条规则集查看 DSL 源。

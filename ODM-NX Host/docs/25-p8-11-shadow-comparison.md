# 25 P8-11 中性影子对比框架（最小实现）

对应阶段：**Phase 8 / P8-11（中性影子对比）**。
相关文档：`docs/08-phase8-candidate-backlog.md`、`docs/19-legacy-web-host-integration.md`、`docs/24-host-configuration-shell.md`。

## 1. 定位

影子对比器用于验证“旧链路参数快照 vs 新 Host 求值结果”的等价性，同时作为未来 ODM 拆解的等价性基线。

- 不引用旧 `CheckListItem` / `ParamSet` / `ConditionPool` 等业务类型；
- Host 侧只消费中性 `Dictionary<string, object?>` 旧参数快照与 Exchange v1 成功结果；
- 不新增数据库表；
- 旧 Web Shell 只通过 JSON 入口暴露，不泄漏 Host 类型到旧侧契约。

## 2. Host 侧实现

| 文件 | 说明 |
|---|---|
| `src/OdmNx.Host.Application/Contracts/ShadowComparisonContracts.cs` | `ShadowComparisonRequest` / `ShadowComparisonReport` / `ShadowDifferenceCategory` |
| `src/OdmNx.Host.Application/Interfaces/IShadowComparisonService.cs` | 中性影子对比端口 |
| `src/OdmNx.Host.Application/Services/ShadowComparisonService.cs` | 参数与来源差异比较、数值容差、分类覆盖 |

### 2.1 输入

- `ScenarioId`：对比场景标识；
- `LegacyParameters`：旧链路 ParamSet 快照（参数名 → 值）；
- `NewResult`：Host Exchange v1 成功结果 DTO（`EvaluationExchangeResultV1`）；
- `LegacySourceHints`（可选）：旧链路来源提示（参数名 → 来源/规则集引用）；
- `CategoryOverrides`（可选）：按参数名覆盖差异分类；
- `NumericTolerance`：数值容差（默认 `0.0001`）。

### 2.2 对比内容

- 参数并集按参数名（忽略大小写）排序后比较：
  - 两边值等价（标量/数值容差/布尔/列表/字典递归）计入 Matched；
  - 仅旧侧存在、仅新侧存在、值不同均记录为差异；
  - 新侧值为 `"N/A"` 且旧侧不是 `"N/A"` 时默认归类为 `ExpectedDesignDifference`；
  - 其余默认归类为 `SemanticsToConfirm`，可由 `CategoryOverrides` 人工改为 `LegacyBug` / `NewBug` / `ExpectedDesignDifference`。
- 来源比较：
  - 新侧取 `ParameterResolutions` 中 `IsSelected = true` 的 `RuleSetReference`（缺失时取 `SourceLayerKey`）；
  - 与 `LegacySourceHints` 比较，不一致时记录 `Scope = ParameterSources`。

### 2.3 输出

- `ComparedParameterCount / MatchedParameterCount / DifferenceCount`；
- `HasBlockingDifferences`：存在 `LegacyBug / NewBug / SemanticsToConfirm` 时为 true；
- `Differences`：结构化差异项（分类、范围、参数键、旧值、新值、说明）。

## 3. 旧 Web Shell 入口

- `POST /api/odm-nx/shadow/compare`
- 请求 DTO：`OdmNxShadowComparisonRequest`（`ScenarioId`、`LegacyParameters`、`NewResultJson`、可选 `LegacySourceHints`、`CategoryOverrides`、`NumericTolerance`）；
- `NewResultJson` 直接使用 `evaluation/run` 或 `runs/{runId}/result` 返回的 Exchange v1 成功响应信封 JSON；
- 响应：`Result<OdmNxShadowComparisonReportView>`。

## 4. 测试

- `ShadowComparisonServiceTests`：容差内相等、差异分类、N/A 预期设计差异、分类覆盖、来源差异、非法请求；
- 当前 Host 测试共 **118** 个通过（Domain 24 / Authoring 9 / Application 15 / Infrastructure 70）。

## 5. 未包含

- 旧 `CheckListItem` / `ConditionPool` 适配与自动取数（按既定边界不在本轮实现）；
- 规则命中明细的完整 diff（当前仅比较参数与选中来源）；
- 报告 CSV/Markdown 导出（当前输出 JSON 可序列化 DTO）。

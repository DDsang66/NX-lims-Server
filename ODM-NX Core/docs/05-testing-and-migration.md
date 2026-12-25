# 测试策略与迁移路线

## 1. 测试金字塔

| 层级 | 位置 | 内容 |
|---|---|---|
| Core 单元测试 | `tests/ParamEngine.Tests/Expressions` | 值表达式、条件节点、三值逻辑、比较/转换、短路、空值谓词、函数/算术、集合量词、`if`/`let`/`between`/`switch`/`index`/`list`/`map`/`filter`、容差与大小写、集合/字符串/日期函数、深度相等、可读描述 |
| 校验测试 | `tests/ParamEngine.Tests/Validation` | 函数白名单/参数个数、变量作用域、重复 Id、容差配置、新节点结构、深度/节点上限 |
| Runtime 单元测试 | `tests/ParamEngine.Tests/Runtime` | 优先级、StopOnMatch、Actions/DefaultValue/Warnings/动作链、Trace、异常跳过、非法规则集拒绝 |
| 回归基线 | `fixtures/rules-regression` | 旧/新引擎输出对比，样本逐条记录 |
| Infrastructure 集成测试 | 后续 `tests/ParamEngine.IntegrationTests` | 独立测试数据库、EF 映射、规则集发布/激活/回滚 |
| 架构测试 | 后续 `tests/ParamEngine.ArchitectureTests` | 禁止 Core/Application 引用 EF、OpenXml、NX-lims 命名空间等 |

### 当前已搭好的测试模板

- `ConditionEvaluatorTests`：三值逻辑、字段间比较、嵌套字段、空值谓词、函数/算术、字符串/Regex、Any/All/Count、`if`/`let`/`between`/`switch`/`index`/`list`/`map`/`filter`、容差与大小写、集合/字符串/日期函数、集合/字典深度相等、Contains 多类型语义；
- `ExpressionDescriberTests`：条件/值表达式人类可读描述及空子节点安全处理；
- `RuleSetValidatorTests`：合法规则集、函数白名单与 arity、变量未绑定、结构问题收集、新节点作用域、深度/节点上限；
- `ParamEngineRuntimeTests`：Actions 静态/字段取值、StopOnMatch、Trace 未知原因、`reasonCode`、`traceLevel=None`、规则内动作链、找不到规则集抛 `RuleSetNotFoundException`、非法规则集抛出 `RuleSetValidationException`；
- `EvaluationErrorMapperTests`：统一错误码映射、校验问题透传、未知异常信息隐藏、错误响应 JSON 形状；
- `FixtureRuleSetTests`：示例规则集 JSON 反序列化与基线用例验证（包含新节点/函数样例）。

## 2. 旧引擎 → 新引擎迁移步骤

1. **冻结基线**：从现有数据库导出 `basic_param_rule` / `basic_param_structure` / `basic_formula` 及代表性条件池；
2. **写转换器**：`ConditionPattern` → v1 `ConditionNode`（规则见 `database/legacy-mapping.md`），对每条规则做 round-trip；
3. **双跑对比**：旧 `ParamGenerationEngine` 与新 `ParamEngineRuntime` 对同一批样本运行，记录参数与命中差异；
4. **差异分类**：旧实现 bug / 新实现 bug / 语义待确认；不要为了“看起来一致”静默改基线；
5. **导入**：通过迁移脚本/导入器写入 `param_engine` schema，并发布 `legacy-*` 规则集快照；
6. **宿主接入**：NX-lims 调用点改为 Adapter → `IParamEngineRuntime`，先影子调用（dual-run）不切换结果；
7. **切换与清理**：确认差异关闭后切换真实返回，保留旧实现回退开关一段时间，再删除旧引擎代码。

## 3. 迁移验收清单

- [ ] `ConditionPattern` 所有旧字段与嵌套语义有转换用例；
- [ ] 真实规则集基线通过（允许差异必须有明确结论）；
- [ ] 缺失字段/未知语义在 Trace 中可见；
- [ ] `rule_set_versions` 发布/激活/回滚可重复执行；
- [ ] 模块测试不依赖 NX-lims 数据库或项目引用；
- [ ] 宿主 Adapter 不把 Checklist/TestItem 实体泄露给模块。

## 4. 风险登记（初始）

| 风险 | 影响 | 应对 |
|---|---|---|
| 旧 `CompositeCondition` truthy 语义被误解 | 规则结果静默偏差 | 先读取旧实现并补差分样本 |
| 旧 `ValueComparer` 的字符串/数字/日期边界 | 边界规则不命中 | 黄金用例覆盖各种类型组合 |
| `StopOnMatch` 全局停止在规则多时截断 | 后续参数缺失 | 保持 v1 语义，同时在规则集版本中记录；需要时升级 v2 |
| 旧规则 `AssignMatches` 多目标语义不清 | 结果写入错误参数 | 迁移前与数据/业务确认，补用例 |
| 规则集跨 testItem/standard 的筛选逻辑缺失 | 新模块一次全量评估 | 在 host adapter 或 provider 的 version/scope 设计中明确 |
| 条件池持久化绑定 Checklist | 模块无法独立 | v1 采用请求传入，`condition_pools` 仅可选 |

## 5. 后续优化（阶段 4）

- 规则集加载后编译为按字段/参数索引的计划；
- 规则计划缓存（按 version + hash）；
- 批量 Evaluate API；
- 结构化 Trace 指标导出（Prometheus/OpenTelemetry 由 Adapter 接入，Core 仍只依赖 Telemetry Port）；
- 规则编辑器预览接入 `RuleSetValidator` 的校验问题列表与 AST 路径。

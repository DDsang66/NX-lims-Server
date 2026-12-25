# 准备清单与实施进度

对应“迁出 ParamEngine 前的第 9 点准备”的逐步落地状态。

| # | 准备项 | 状态 | 位置 |
|---|---|---|---|
| 1 | 模块架构、分层与依赖规则 | 已完成（模板） | `ARCHITECTURE.md` |
| 2 | 旧代码依赖清单与去向 | 已完成（初版） | `docs/01-dependency-inventory.md` |
| 3 | 表达式树 DSL + JSON Schema + 三值语义 | 已完成（v1：三层 AST + 空值谓词 + 函数/算术/量词 + `if`/`let`/`between`/`switch`/`index`/`list`/`map`/`filter` + 比较容差与大小写选项 + 集合/字符串/日期函数 + 深度相等 + 静态校验器 + 可读描述） | `docs/02-expression-tree.md`、`contracts/condition-tree.v1.schema.json`、`contracts/rule-set.v1.schema.json` |
| 4 | 独立数据库 Schema v1 + 旧表映射 | 已完成（草案） | `database/schema-v1.sql`、`database/legacy-mapping.md`、`docs/03-database-schema.md` |
| 5 | 规则回归样本与输出基线 | 已完成（示例基线） | `fixtures/rules-regression/` |
| 6 | ODM / 宿主接入契约 | 已完成（v1 计算交换协议：进程内为主 + HTTP 镜像、错误模型、版本轴、traceLevel） | `docs/04-integration-contract.md`、`contracts/evaluation-contract.v1.json` |
| 7 | 架构模板工程 | 已完成（可编译骨架） | `src/ParamEngine.*`、`tests/ParamEngine.Tests` |
| 8 | 真实规则语料与旧/新双跑 | 待进行 | 从 NX-lims 数据库导出后补充 |
| 9 | 旧 `ConditionPattern` 转换器 | 待进行 | 目标位置 `ParamEngine.Core/Compatibility` 或独立迁移工具 |
| 10 | 数据库规则集 provider 与发布/回滚用例 | 待进行 | `ParamEngine.Infrastructure` / `Application` |
| 11 | 宿主 Adapter 与影子调用切换 | 进行中（宿主映射、ParamSet/条件回流、分层多轮编排、DI 与遥测桥已实现；影子调用与旧调用点切换待进行） | NX-lims `src/Application/Service/ParamEngineAdapter/` |

## 当前验证记录

- `dotnet build "ODM-NX.Core.sln"`：通过；
- `dotnet test "ODM-NX.Core.sln"`：46 个测试通过；
- 已补齐确定性语义节点/函数（`if`、`let`、`between`、`switch`、`index`、`list`、`map`、`filter`、比较容差与大小写选项、集合/字符串/日期函数）、集合/字典深度相等、规则内动作链、`RuleSetValidator` 静态校验（运行时默认启用，失败抛 `RuleSetValidationException`）、`ExpressionDescriber` 可读描述与计算交换协议 v1（`traceLevel`、`reasonCode`、`RuleSetNotFoundException`、错误码常量）；
- `ParamEngine.Api` 冒烟：`POST /api/param-engine/evaluate` 使用示例规则集返回 `FiberType=Synthetic`、`BuyerCode=Mango` 及规则 Trace；已实测严格 JSON 校验与 400/404 统一错误响应；
- NX-lims 宿主工程已添加 ODM-NX Core 项目引用并构建通过（0 error）；宿主 Adapter 冒烟验证通过（跨层参数回流、请求元数据映射与 ParamSet 合并）。

## 外层领域模型设计（进行中）

- 由内到外梳理宿主配置域模型（参数定义/需求/生产/结果、Standard/Item/Buyer 归属、多标准合并与作用域规则集）：见 `docs/06-outer-domain-model.md`；
- 已确认：新宿主采用模块化单体 + 绞杀者迁移，落点 `ODM-NX Host/`（独立 solution：Domain / Application / Infrastructure / Integration + tests）；新旧模型并行；新宿主与 Core 使用独立新数据库；先完成聚合根设计再 SQL 建表；线上简单买家保留，新架构面向复杂买家并以旧买家做影子验证；
- 已建立 `ODM-NX Host/` 项目骨架并构建通过（0 warning / 0 error）；下一步：宿主聚合根设计；
- 在模型决策点确认前，暂不继续推进旧 `ParamStructure/ParamRule` 到快照的机械迁移。

## 下一步建议顺序

1. 用 NX-lims 真实数据补 `fixtures/rules-regression/real/**`，先冻结旧引擎输出；
2. 实现 `ConditionPattern -> ConditionNode` 转换器并做 round-trip 对比；
3. 实现 `ParamEngineDbContext` 读取 `rule_set_versions` 的 provider；
4. 在 NX-lims 中新增宿主 Adapter，先影子运行新引擎；
5. 差异清零后切换调用点，保留回退开关，最后清理旧 ParamEngine 代码。

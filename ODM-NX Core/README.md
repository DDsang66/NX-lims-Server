# ODM-NX Core

ParamEngine 独立计算模块的架构模板与前期准备资产。

## 快速导航

- 架构与依赖规则：[ARCHITECTURE.md](ARCHITECTURE.md)
- 准备进度与后续步骤：[ROADMAP.md](ROADMAP.md)
- 旧代码依赖清单：[docs/01-dependency-inventory.md](docs/01-dependency-inventory.md)
- 表达式树语义：[docs/02-expression-tree.md](docs/02-expression-tree.md)
- 独立数据库设计：[docs/03-database-schema.md](docs/03-database-schema.md)
- ODM / 宿主接入契约（计算交换协议 v1）：[docs/04-integration-contract.md](docs/04-integration-contract.md)
- 测试与迁移路线：[docs/05-testing-and-migration.md](docs/05-testing-and-migration.md)
- 外层领域模型设计（由内到外指引宿主配置模型）：[docs/06-outer-domain-model.md](docs/06-outer-domain-model.md)
- JSON Schema：`contracts/condition-tree.v1.schema.json`、`contracts/rule-set.v1.schema.json`
- SQL 脚本：`database/schema-v1.sql`
- 旧表映射：`database/legacy-mapping.md`
- 回归样本：`fixtures/rules-regression/`
- 外层领域模型思考指引与候选分层方案：`docs/06-outer-domain-model.md`

## 当前模板已包含

- 纯核心三层 AST（`ValueExpression` / `ConditionNode` / `AssignAction`）与三值逻辑求值器，含 `if` / `let` / `between` / `switch` / `index` / `list` / `map` / `filter`、比较容差与大小写选项、集合/字符串/日期确定性函数（`ParamEngine.Core`）
- 规则集静态校验器 `RuleSetValidator`（函数白名单、变量作用域、深度/节点上限；运行时默认启用）
- 人类可读表达式描述 `ExpressionDescriber`、集合/字典深度相等、规则内动作链
- 规则集运行时编排与 Trace（`ParamEngine.Application`）
- 独立 EF Core `ParamEngineDbContext` 骨架与 JSON 文件 provider（`ParamEngine.Infrastructure`）
- 可选的 HTTP 薄壳 `ParamEngine.Api`
- 示例规则集、基线输出与测试模板

## 构建

```bash
dotnet build "ODM-NX Core.sln"
```

> 说明：这是迁出工作的起步模板，不等同于已经迁移完 NX-lims 现有 ParamEngine。真实规则样本、旧 `ConditionPattern` 转换器、数据库 provider 和宿主 Adapter 仍按 ROADMAP 推进。

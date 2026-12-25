# ODM-NX Core AGENTS

## 目录定位

本目录是 ParamEngine 迁出 NX-lims 的独立模块工作区与架构模板。它不是 NX-lims 现有运行时代码的一部分，当前运行时仍使用 `src/` 下的旧 ParamEngine。

## 工作约定

1. **保持零宿主依赖**：`ParamEngine.Core` 不得引用 EF、日志框架、OpenXml、Mapster、ASP.NET 或 NX-lims 类型；`ParamEngine.Application` 只依赖 Core 和端口。
2. **数据结构变更先改文档/SQL**：新增表或字段时先更新 `database/schema-v1.sql` 与 `docs/03-database-schema.md`，再同步 Infrastructure 映射；不要在宿主数据库中直接改映射字段。
3. **表达式语义以文档为准**：修改 AST/求值语义时必须更新 `docs/02-expression-tree.md` 与回归样本；破坏性变更提升 `schemaVersion` 并提供迁移。
4. **旧代码不静默搬迁**：旧 `ConditionPattern`、`ValueComparer` 等迁移前先补差分用例，语义差异登记到 `docs/05-testing-and-migration.md`。
5. **宿主适配器不放进 Core**：CheckList/TestItem/Buyer/Standard 等实体转换留在宿主侧 Adapter。
6. **文档同步**：完成阶段性改动后更新 `ROADMAP.md`、相关 `docs/` 和本文件；本目录新增的子目录如出现独立职责，按仓库约定补充该子目录 `AGENTS.md`。
7. **构建验证**：修改后至少运行 `dotnet build "ODM-NX Core.sln"`（或对应项目编译），如环境无法构建需明确说明。
8. **核心计算不可变、外层协议可小幅演进**：`ParamEngine.Core` 的 AST/求值语义/三值逻辑/无状态确定性计算不可因宿主外壳变化而修改；宿主外壳或外层领域模型变化较大时，可小幅调整 `ParamEngine.Application` 的交换字段需求协议，但必须同步 `contracts/evaluation-contract.v1.json` 与 `docs/04-integration-contract.md` 并保持版本化，宿主概念不得进入 Core 计算逻辑。

## 当前阶段

架构模板与第 9 点准备文档已完成初版；Core 语义已补齐 `if` / `let` / `between` / `switch` / `index` / `list` / `map` / `filter`、比较容差与大小写选项、集合/字符串/日期确定性函数、深度相等、规则内动作链、`RuleSetValidator` 静态校验与 `ExpressionDescriber` 可读描述；计算交换协议 v1（`docs/04-integration-contract.md` + `contracts/evaluation-contract.v1.json`）已定型；HTTP 外壳已实现严格 JSON 校验与统一错误映射；NX-lims 宿主 Adapter（条件/ParamSet 映射、分层多轮编排、DI 与遥测桥）已实现；外层领域模型设计已形成初稿（`docs/06-outer-domain-model.md`），并已建立独立顶层目录 `ODM-NX Host/` 的模块化单体项目骨架（Domain / Application / Infrastructure / Integration + tests）。真实规则语料、旧模式转换器、数据库 provider 与影子调用切换仍待后续阶段实现。

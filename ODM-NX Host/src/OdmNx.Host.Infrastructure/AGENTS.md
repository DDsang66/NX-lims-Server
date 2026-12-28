# OdmNx.Host.Infrastructure AGENTS

- 宿主基础设施层：新数据库 EF 映射、仓储实现、作用域化规则集快照 provider。
- 使用独立新数据库，不得复用旧宿主 `dbContext` 或跨库外键。
- 新增表/字段前先更新聚合模型、SQL 脚本与数据库文档，再同步 EF 映射。
- 实现 Application 端口；持久化实体不得泄露给 Domain/Application。
- 当前阶段：已完成 Phase 1–7 基础设施（通用封装、各配置聚合、Publication/Binding/Policy、`ScopedRuleSetProvider`、Phase 7 运行时查询仓储方法）；本工程显式引用 `ParamEngine.Core` 以承载 provider 端口与快照类型。

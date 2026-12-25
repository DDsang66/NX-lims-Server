# ODM-NX Core / database AGENTS

- 所有 schema 变更先修改版本化 SQL 脚本（当前 `schema-v1.sql`），保持幂等。
- 不得添加指向 NX-lims 表的外键；外部标识使用不透明字符串/值。
- 修改 SQL 后同步 `docs/03-database-schema.md`、`database/legacy-mapping.md` 和 Infrastructure 映射骨架。
- 运行时读取 `param_engine.rule_set_versions` 已发布快照，定义表不直接被运行时查询。

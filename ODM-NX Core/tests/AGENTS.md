# ODM-NX Core / tests AGENTS

- 测试必须独立于 NX-lims 数据库和宿主项目引用。
- 每个新表达式节点或运行时语义至少补一个单元测试；真实规则迁移前先加入 `fixtures/rules-regression` 基线。
- 不得为了通过测试而修改基线样本；差异应登记在 `docs/05-testing-and-migration.md`。
- 运行：`dotnet test "ODM-NX.Core.sln"`。

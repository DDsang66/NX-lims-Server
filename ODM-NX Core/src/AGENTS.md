# ODM-NX Core / src AGENTS

- 依赖方向：`Api → Infrastructure/Application → Core`，禁止反向引用。
- `ParamEngine.Core` 只允许 BCL / System.Text.Json；新增外部依赖前先更新 `ARCHITECTURE.md` 并说明理由。
- 新表达式节点/语义变更必须同步 `docs/02-expression-tree.md`、`contracts/condition-tree.v1.schema.json` 和回归样本。
- 宿主实体与模块模型转换放在宿主 Adapter，不放入本目录。
- 修改后运行 `dotnet build "ODM-NX.Core.sln"` 和 `dotnet test "ODM-NX.Core.sln"`。

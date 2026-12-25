# ODM-NX Core / contracts AGENTS

- `condition-tree.v1.schema.json` 与 Core `ConditionNode` / `ValueExpression` 必须保持一致；`rule-set.v1.schema.json` 描述规则集与 `AssignAction`；破坏性变更提升版本号并保留旧 schema。
- `evaluation-contract.v1.json` 描述宿主请求/响应，变更时同步 `docs/04-integration-contract.md`。
- Schema 文件必须是合法 JSON，新增字段时明确 nullable/default。

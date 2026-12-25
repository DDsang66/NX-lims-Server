# ODM-NX Core / fixtures AGENTS

- 回归样本只追加、不静默改写；需要变更期望结果时在提交说明和 `docs/05-testing-and-migration.md` 记录原因。
- 新增真实业务样本放在 `rules-regression/real/<domain>/`，保持请求与期望输出成对。
- 样本中的外部 id 可脱敏，但字段路径和值类型必须保持与真实规则一致。

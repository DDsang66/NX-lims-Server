# OdmNx.Host.Integration AGENTS

- 新旧宿主桥接层：旧宿主聚合（CheckListItem / ConditionPool / TestItem / Standard / Buyer 等）与新模型之间的转换。
- `CheckListItem`、订单、测试点等外部业务上下文只在本层翻译为中性 `EvaluationRequest` / 映射回外部结构；不得进入 Host Domain/Application 模型或服务签名（见 `docs/06-runtime-orchestration.md`）。
- 禁止反向引用现有 Web 宿主工程（循环引用）；旧类型由组合根注入端口或后续抽取的 legacy contracts 项目提供。
- 旧买家作为新复杂买家的影子验证基线：转换与双跑差异需可追溯，不得静默抹平差异。
- 当前阶段：骨架，待新模型确定后补充旧宿主适配器。

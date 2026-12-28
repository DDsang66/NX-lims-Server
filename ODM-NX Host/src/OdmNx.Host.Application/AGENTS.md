# OdmNx.Host.Application AGENTS

- 应用层：用例编排、端口接口、契约模型、配置期校验、分层求值编排。
- 依赖方向：Domain + ODM-NX Core（ParamEngine.Core / ParamEngine.Application）；禁止直接访问 DbContext / EF。
- 规则集快照通过 `IParamRuleSetProvider` / Application 端口获取；调用计算核心使用 `IParamEngineRuntime.EvaluateAsync`。
- 配置期校验（参数需求、生产者、作用域、优先级）属于本层，表达式结构校验复用 Core `RuleSetValidator`。
- 当前阶段：已完成 Phase 1–7 应用层用例、端口与中性运行时编排（`Orchestration/`：套餐选择、适用性、计划解析、编排器；`Contracts/RuntimeContracts.cs`）。

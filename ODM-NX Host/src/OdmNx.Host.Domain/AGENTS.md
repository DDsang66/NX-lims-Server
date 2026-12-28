# OdmNx.Host.Domain AGENTS

- 纯宿主领域层：聚合根、值对象、枚举、领域服务、领域事件。
- 只允许 BCL 依赖；禁止 EF/ASP.NET/日志/旧宿主实体/ODM-NX Core 基础设施。
- 聚合设计先于 SQL 与 Infrastructure 映射；行为方法内维护聚合不变式。
- 当前阶段：已完成 Phase 1–6 聚合根与领域模型（ParamDefinition / TestItem / ParameterScopes / Buyer / RuleSetPublication / TestItemStandardBinding / RequirementPolicy / ApplicabilityPolicy）。

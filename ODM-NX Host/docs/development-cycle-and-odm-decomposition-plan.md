# 23 开发周期与 ODM 拆解复现计划

> 状态：**计划说明（2026-12-25）**。本文记录在 ODM 业务方不接受 DLL 注入 / 文件夹复制注入的约束下，当前采用的折中路线、后续开发周期与目标，以及未来全部打散复现到 ODM 架构前需要做的准备。
>
> 相关文档：`docs/13-frontend-integration-discussion.md`、`docs/17-evaluation-run-persistence.md`、`docs/18-host-exchange-protocol.md`、`docs/19-legacy-web-host-integration.md`、`docs/20-evaluation-input-contract.md`、`docs/21-p8-08-batch-evaluation.md`、`docs/22-p8-12-na-authorization.md`、`host-integration-guide.md`。

## 1. 背景与总策略

### 1.1 外部约束

- ODM 业务方不接受 **DLL 注入**（视为黑盒、不可控）；
- 也不认可 **文件夹复制注入**（认为没有融入 ODM 自身架构）；
- 最终接入形态需要贴合 ODM 自身的宿主架构与数据库设计（具体规范待 ODM 提供架构说明与数据库设计对接文档）。

### 1.2 折中策略（三阶段）

```text
阶段 1：独立模块继续演进
        + 接入 NX-lims-Server 外部宿主与前端，做可视化演示
        ↓  证明价值、冻结业务语义、收集反馈
阶段 2：对照 ODM 架构说明 + 数据库设计做映射设计
        ↓
阶段 3：按 ODM 架构打散复现（以现有封装为蓝本和回归基线）
```

### 1.3 核心原则

把资产分成两类管理：

- **可移植资产**（高价值、尽量与平台无关）：Core 计算内核、Authoring（DSL/DTO/JSON 编译与预览）、规则集规范 JSON + 内容哈希、Host Domain/Application 的规则语义（编排、来源裁决、N/A、能力提供者、验证、回放）、外部交换契约、夹具与回归测试；
- **平台适配资产**（可替换、控制投入）：EF/仓储实现、DbContext 与迁移、DI 注册、旧宿主适配器、NX-lims 前端接口、部署脚本。

---

## 2. 开发周期与目标

### Cycle 0：NX-lims 可视化演示闭环（当前 ~ 2–3 周）

**目标**：让业务在 NX-lims 前端看到完整价值——配置 → 发布 → 计算 → 人工裁定/Trace → 回放。

**范围**

1. 旧宿主侧（`src`）：
   - 复用已实现的 `IOdmNxEvaluationPort` + `OdmNxAdapter` + 进程内 transport（见 `docs/19`），接通真实检测单/条件池数据；
   - 为管理后台补 Host 配置/Authoring 的调用端点（参数目录、测试项需求、标准/贡献、买家套餐、绑定、策略、规则 DSL 编辑/预览/草稿/发布）；
2. 前端可视化：
   - 配置页面（含 DSL 编辑器 + 诊断 + Preview + 发布流转）；
   - 求值/结果页面（参数、可读描述、人工裁定项 `validation.items`、N/A/覆盖决策、来源与 Trace、回放/重评估入口）；
   - 使用 Pilling（`PFO_008`）等真实案例做演示数据与脚本；
3. 补 Host 侧前端所需的最小查询能力（列表/筛选/下拉候选/引用反查），这是配置页能落地的前置（对照 `docs/13`）。

**交付物**

- 可运行的 NX-lims 演示环境 + 演示脚本 + 演示夹具集；
- 配置/预览/发布/求值/回放端到端可走通；
- 一份《可拆解资产清单 + 端口/数据映射模板》（见第 3 节）。

**验收标准**

- 业务人员在前端完成"改一条规则 → 预览 → 发布 → 计算 → 看到人工裁定与 Trace"全链路；
- Pilling、标准逻辑夹具回归全绿；
- 演示中不依赖手工改库。

> 并行不阻塞项：P8-11 影子对比框架可提前做最小实现（旧 `ParamSet` vs 新 `EvaluationRunResult` 对比），它既是 NX-lims 切换验证工具，也是将来 ODM 拆解后的等价性基线。

### Cycle 1：演示稳定与迁移工具补齐

**目标**：从"能演示"到"敢切换"，并为拆分做好数据准备。

- 配置一致性校验（贡献声明 vs 规则实际产出、字段路径 Warning、plan-only 预演）；
- 配置导入/导出工具：能把 Host 全部配置（参数定义、测试项需求、标准/贡献、买家套餐、绑定、策略、发布快照 + 源文档）导出为可读 JSON/脚本；
- 影子对比（P8-11）；视需要补 P8-10 旧主数据导入（旧规则不转换，P8-09 不实施）；
- 用真实语料扩充 golden regression。

### Cycle 2：ODM 架构映射与拆解设计（ODM 文档到位后启动）

**输入**：ODM 宿主架构说明、数据库设计对接文档（及编码/命名/部署/权限规范）。

**目标**：产出可评审、可排期的《拆分映射与实施方案》。

- 模块/文件级映射矩阵：`Core / Authoring / Domain / Application / Infrastructure / Exchange / Integration → ODM 工程与分层`；
- 接口/端口映射表：每个 Host 端口在 ODM 用什么实现（数据访问、规则存储、授权 `IApplicabilityOverrideAuthorizer`、能力提供者目录、运行记录/回放、时钟、日志遥测）；
- 数据库映射表：`odm_nx_host` 每张表/字段/JSON 列 → ODM 数据库设计（表名、主键、审计列、状态枚举、JSON 存储约定、排序规则、迁移方式）；
- 主数据与编码映射表（参数名、测试项编码如 `PFO_008`、标准、买家等）；
- 工作分解、工作量估算、风险与回退方案；明确"保留源码迁移"与"按 ODM 规范重写"的边界。

**验收**：ODM 架构师/业务方评审通过，拆解范围和顺序确认。

### Cycle 3：打散复现到 ODM 架构

**目标**：按映射矩阵实施，以现有封装为蓝本与回归基线。

- 可移植逻辑按 ODM 分层落地（Domain/Application 语义不变，Core 与 Authoring 复用或按 ODM 规范纳入其工程结构）；
- 平台适配层按 ODM 的数据访问/DI/认证/前端规范重写；
- 执行 golden 回归 + 影子对比（旧 NX-lims/旧 ODM vs 新实现）；
- 数据迁移与验收、切换。

---

## 3. 全部拆分需要做的准备

### 3.1 架构与映射资料准备（等 ODM 文档 + 先建模板）

- 维护**依赖映射模板**：每个项目/文件 → ODM 目标工程/分层；明确禁止依赖（如 Domain 不碰 EF、Application 不碰 DbContext）；
- 维护**端口与适配器清单**（拆分时的"改动热点"）：
  - Core 侧：`IParamRuleSetProvider`、`IConditionEvaluator`、`IParamEngineTelemetry`；
  - Host 用例/编排端口：`IEvaluationOrchestrator`、`IEvaluationRunService`、`IApplicabilityOverrideAuthorizer`、`ICapabilityProviderCatalog`、`IEvaluationReplayRuntime`、`IEvaluationRunStore`、`IUnitOfWork`、`IClock`、各聚合 Repository；
  - 旧宿主侧：`IOdmNxEvaluationPort`、`IOdmNxEvaluationTransport`。
  - 每一项预先写明"在 ODM 里由谁实现/可替换成什么"；
- 维护**契约冻结清单**：Core AST `schemaVersion`、Exchange v1、Batch v1、输入契约 v1、运行记录 JSON `recordVersion`、错误码/诊断码、N/A 与来源裁决语义。拆到 ODM 后这些语义必须保持不变，便于对比和验收。

### 3.2 代码层面的可拆性约束（从现在开始继续遵守）

- 业务逻辑保持在 Domain/Application/Authoring/Core 内部，不写在 EF 仓储、Controller、DbContext 或 SQL 里；
- 数据库访问、DI 组装、序列化选项都收敛在 Infrastructure/Exchange 层，方便整体替换；
- 规则存储保持"规范 JSON + 内容哈希 + `schemaVersion`"，与表结构解耦——ODM 只要按它的库设计存这个 JSON 就能复现计算；
- Host 模块不出现 NX-lims 类型/字段/枚举；旧类型只在旧 src 适配器出现；
- NX-lims 专属前端接口/Controller 尽量薄，只做映射与展示，避免把业务逻辑沉淀在里面导致将来只能"连着前端重写"；
- 测试分层：Domain/Application/Authoring 单测不依赖 EF；夹具、JSON Schema 往返、回放对比作为**跨实现回归基线**。

### 3.3 数据与配置迁移准备

- **配置导出能力**：将 Host 当前配置全量导出为可读、可校验的 JSON/脚本（含源文档），作为 ODM 初始化导入来源；
- **数据库映射准备**：整理现有表/列/枚举/审计字段/乐观锁/JSON 列清单（已有 `database/schema-v1.sql` 与 `Infrastructure/Persistence/Migrations`，可整理成映射表交给 ODM 数据库设计）；
- **规则集迁移策略**：源文档 + 规范 JSON 双份迁移；校验内容哈希、发布状态、Active 版本；
- **运行记录取舍**：明确历史 `evaluation_runs` 是否迁移（若不迁，保留在 NX-lims 侧归档）；若迁，只迁必要字段/JSON 并提供导出；
- **主数据编码对齐**：提前收集 ODM 的参数名、测试项、标准、买家编码，与 Host 现有编码做对照表/映射规则；
- **迁移校验**：记录数、哈希、状态、关键样例结果的核对清单。

### 3.4 前端与接口准备

- 前端只依赖 NX-lims 后端门面 API；把 UI 需要的字段（配置字段、输入契约、结果投影、人工裁定/Trace）整理成映射文档，后续换到 ODM 前端规范时可替换 API/DTO 层而保留交互与 DSL 编辑器设计；
- 条件编辑、规则工作台（DSL 编辑 + 诊断 + 预览 + 草稿发布）尽量做成与具体宿主无关的前端组件/交互方案。

### 3.5 验证与验收基线

- **Golden 基线集**：固定配置 + 规则集快照 + 请求 → 预期 Parameters/Validation/Resolutions/Trace（覆盖 Pilling、标准逻辑夹具、N/A、来源冲突、能力路由、批量、回放）；
- **影子对比（P8-11）**：先用于 NX-lims 旧链路对比，拆分后同一套对比器用于"新 Host 基线 vs ODM 重写实现"；
- **拆分验收门**：
  1. 行为等价：关键场景 + 批量 + 回放结果一致，差异可解释；
  2. 架构符合：依赖方向、分层、命名、DI、数据库规范通过 ODM 评审；
  3. 数据一致：迁移核对通过；
  4. 业务验收：演示与真实场景确认。

### 3.6 需要提前向 ODM 索取/确认的资料清单

除《ODM 宿主架构说明》《数据库设计对接文档》之外，还需确认：

- ODM 宿主工程分层与模块注册方式、部署形态（单体/服务/多租户）、目标 .NET 版本与包管理；
- 数据访问框架/规范、表命名与 schema、主键/审计/乐观锁/软删约定、JSON 存储列约定、迁移工具；
- 认证/授权模型（特别是强制适用授权 `IApplicabilityOverrideAuthorizer` 的落点与审计字段）；
- 日志/监控/遥测接入方式（Core `IParamEngineTelemetry`）；
- 前端框架、接口约定、枚举本地化与错误码规范；
- ODM 现有参数/测试项/标准/买家主数据模型与编码，以及规则配置的归属/审批流程；
- ODM 对规则表达方式是否有既有约定（决定 DSL/结构化 DTO 是否需要适配）。

---

## 4. 风险与对策

| 风险 | 对策 |
|---|---|
| ODM 架构/DB 文档到位晚，拆解范围与工作量无法估算 | 先积累端口清单、映射模板、可移植资产清单；不基于猜测写 ODM 适配代码 |
| 拆分时大量返工 | 从现在起把平台相关代码收敛在 Infrastructure/旧适配器/前端 API；业务逻辑优先沉淀到可移植层 |
| 拆分后语义漂移 | 冻结契约版本；golden 基线 + 影子对比作为等价性门槛 |
| 业务方对方案仍有疑虑 | 先做 NX-lims 可视化演示证明价值（配置化、可追溯、人工裁定、能力路由）；最终形态明确按 ODM 架构落地并邀请其评审映射方案 |
| NX-lims 专属投入过多 | 前端只做薄门面；优先可复用组件与契约，控制不可复用页面/脚本的范围 |

---

## 5. 当前立即可做的事（不等待 ODM 文档）

1. 推进 Cycle 0 的 NX-lims 演示：管理后台接入 Host 配置/Authoring 服务 + 前端配置与求值页面 + 演示夹具；
2. 补齐配置页所需的最小查询接口（列表/候选/反查）；
3. 整理《端口与数据映射模板》《Golden 回归基线清单》；
4. 视排期提前做 P8-11 影子对比最小实现，为 NX-lims 切换和未来 ODM 拆解共用。

---

## 6. 状态说明

- 本文为计划说明，不改变现有代码与契约；
- 后续在 ODM 宿主架构说明与数据库设计对接文档提供后，更新本文第 3 节映射细节并固化为正式开发计划；
- 当前 Phase 8 剩余待办（P8-09 / P8-10 / P8-11）与本文 Cycle 1 的迁移/影子对比目标对齐。

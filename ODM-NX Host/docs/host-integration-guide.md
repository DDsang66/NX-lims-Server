# ODM-NX Host 独立接入与外部适配指导

> 本文说明把 ODM-NX Host 与 ParamEngine Core 作为独立 .NET 8+ 模块接入任意项目时，哪些能力已经可以直接复用、需要准备什么、如何通过交换协议/适配器边界对接，以及当前仍缺失的外部接口。

## 0. 术语约定：`Host` 指什么

本文件中：

- **`ODM-NX Host` / `OdmNx.Host.*`**：指承载 `ParamEngine.Core` 的**可复用业务宿主模块**（类库集合），负责配置领域模型、需求契约、规则发布与 Authoring、运行编排、持久化、外部交换协议；它不是可运行的 Web 进程。
- **`ODM-NX Core` / `ParamEngine.Core`**：纯净、无状态的计算内核；只被 Host 消费。
- **接入端 / 组合根 / Consumer**：实际运行 Host 的应用项目，例如当前旧 Web 宿主、未来 ODM 项目或独立部署的 HTTP 外壳。
- **Host 的 `Host` 语义来自 Core/Host 配对**：Host 是 Core 的宿主层，不表示“Web Host”或部署容器。

如果未来 Host 明确演进为跨 NX-lims / ODM 的独立平台，可再整体评估是否改名为 `ODM-NX Platform` / `OdmNx.Platform.*`；当前阶段维持现有命名，通过文档统一语义。

## 1. 结论速览

| 能力 | 任意 .NET 8+ 适配项目能否直接接入 | 接入方式 |
|---|---|---|
| 计算 / 规则求值 | ✅ 可以 | 引用 Host 程序集 + P8-07 外部交换协议/映射器 |
| 运行记录保存 / 查询 / 确定性回放 | ✅ 可以 | `IEvaluationRunService` + `evaluation_runs` 迁移 |
| 规则编写 / DSL / 预览 / 发布 | ✅ 进程内可以 | `OdmNx.Host.Authoring` + `IRuleAuthoringApplicationService` / `IRuleSetPublicationService` |
| 配置管理（参数、需求、标准、买家等） | ✅ 进程内可以 | `OdmNx.Host.Application` 公开配置服务 |
| 配置管理跨进程/HTTP JSON 对接 | ❌ 尚未提供 | 目前没有正式 Host Configuration API/协议 |
| 独立数据库 | ⚠️ 需要准备 | 独立 Host 库 + 执行 Host EF 迁移；默认 Infrastructure 面向 SQL Server |
| 旧业务数据（CheckListItem/Order 等） | ⚠️ 需适配 | 由消费端/适配器映射，Host 不包含旧类型 |

一句话：**Host + Core 作为独立模块，计算、运行记录和进程内配置接入已经自包含；运行协议（P8-07）是完整的，但“配置管理只通过 JSON/HTTP 对接 Host”的能力还需要补 Host Configuration API v1。**

## 2. 依赖方向

```text
外部业务 / Shell / 适配项目
  → 旧端口或适配器（只在消费端）
  → OdmNx.Host.Application（公开用例、契约、Exchange）
  → OdmNx.Host.Domain / OdmNx.Host.Authoring / OdmNx.Host.Infrastructure（DI 使用）
  → OdmNx.ParamEngine.Application / ParamEngine.Core
```

红线：

- Core 只由 Host 消费，外部项目不直接引用 `OdmNx.ParamEngine.*`；
- Host Domain/Application 不认识 CheckListItem/Order/TestPoint 等外部业务类型；
- 外部项目只通过 Host.Application 公开接口或 P8-07 Exchange 契约接入；
- 外部业务代码若需要保持解耦，可定义本项目的旧端口（只出现旧类型），适配器内部再映射到 Host 契约。

## 3. 接入前提

### 3.1 框架与程序集

- 目标项目：.NET 8.0 及以上；
- 引用：`OdmNx.Host.Application`、`OdmNx.Host.Infrastructure`；
- 需要规则编写时另行注册/调用 `OdmNx.Host.Authoring` 能力（由 Application 依赖引入）。

### 3.2 数据库

- 准备独立 `OdmNxHost` 数据库（至少独立 schema `odm_nx_host`）；
- 执行 Host EF 迁移（`HostDbContext` 迁移程序集）；
- 默认 Infrastructure 注册 `UseSqlServer`，连接到非 SQL Server 时需要替换 Infrastructure 实现（Application 端口不变）；
- 旧业务数据库保持原样，Host 不写旧表。

### 3.3 配置数据

即使外层 shell 数据已经完善，Host 自己的配置数据仍需先准备：

- Active `ParamDefinition`（输出参数、控制参数）；
- `TestItem` 及需求组/需求项；
- `Standard` / `StandardFamily` / `ProcedureProfile` 及其参数贡献、能力、规则集引用；
- 已发布/Active 的 `RuleSetPublication`；
- 需要的 `Buyer` / `BuyerPackage` / `BuyerManualPolicy` / `TestItemStandardBinding` 等。

当前可通过 Host.Application 配置服务、Authoring/Publication 服务或初始化脚本导入；P8-10 旧配置导入器尚未实现。

## 4. 计算接入

### 4.1 进程内组合根

```csharp
builder.Services.AddHostApplicationServices();
builder.Services.AddHostInfrastructure(hostConnectionString);
```

调用路径：

```text
外层数据
  → EvaluationRequest / EvaluationExchangeRequestV1
  → IEvaluationOrchestrator.EvaluateAsync（不落库）
     或 IEvaluationRunService.EvaluateAndStoreAsync（落库 + 返回 RunId）
  → EvaluationRunResult
```

### 4.2 通过 P8-07 交换协议

相关文件：

- Schema：`contracts/host-evaluation-exchange.v1.schema.json`
- DTO / Mapper / 编解码：`src/OdmNx.Host.Application/Exchange/`
- 说明：`docs/18-host-exchange-protocol.md`

外部调用方还可在提交求值前查询 Host 的**计算输入契约**（只读元数据，不做运行期强校验）：

```csharp
var contract = await inputContractService.GetAsync(new EvaluationInputContractRequestV1
{
    TestItemId = "PILLING",
    StandardIds = new[] { "ISO-12945-2" },
    BuyerId = "SFL_NGB_10001"
});
```

- Schema：`contracts/host-evaluation-input-contract.v1.schema.json`
- DTO / 编解码：`EvaluationInputContractDtos.cs` / `EvaluationInputContractJson.cs`
- 说明：`docs/20-evaluation-input-contract.md`
- 字段区分 `ExternalInput / HostInjected / PolicyDerived / LayerOutput`；外部 UI 只展示/收集 `ExternalInput`，运行期缺失仍按 Host P8-01/P8-02 处理。

编解码入口：

```csharp
var requestResult = EvaluationExchangeJson.DeserializeRequest(requestJson);
var runResult = await runService.EvaluateAndStoreAsync(requestResult.Value!);
var responseJson = EvaluationExchangeJson.SerializeSuccess(runResult.Value!);
```

成功/失败统一信封：

- 请求携带 `contractVersion: "1.0"`；
- 成功：`{ contractVersion, success: true, data }`；
- 失败：`{ contractVersion, success: false, error: { code, message, details } }`。

### 4.3 最小示例

配置已就绪：

- `ParamDefinition`: `PillingGrade` (String, Active)；
- `TestItem`: `PILLING`，需求 `PillingGrade`；
- `Standard`: `ISO-12945-2`，RuleSetRef = `Standard:ISO-12945-2@1.0.0`，贡献 `PillingGrade`；
- 规则集 `Standard:ISO-12945-2@1.0.0` 已发布并激活。

请求：

```json
{
  "contractVersion": "1.0",
  "testItemId": "PILLING",
  "standardIds": ["ISO-12945-2"],
  "buyerId": "SFL_NGB_10001",
  "packageSelections": [],
  "inputs": { "WashRequired": true },
  "capabilitySelections": [],
  "applicabilityOverrides": [],
  "traceLevel": "Rules",
  "externalReference": "EXT-001"
}
```

响应 `data` 包含 `runId / outcome / parameters / validation / plan / parameterResolutions / layerExecutions.ruleTraces`，外层再映射为自己的模型。

### 4.4 运行记录与回放

- `IEvaluationRunService.EvaluateAndStoreAsync` 成功后写入 `evaluation_runs`；
- 按 `RunId` 查询记录/结果、过滤摘要；
- 确定性回放使用保存的 `EvaluationPlanSnapshot` 与精确规则集 Reference（允许 Archived 快照），不重新解析当前配置；
- `ReevaluateWithCurrentConfigAsync` 是按当前配置重评估，与回放分离；
- 详见 `docs/17-evaluation-run-persistence.md`。

## 5. 配置接入

### 5.1 进程内配置服务

同一 .NET 项目/组合根中，直接调用 Host.Application 公开配置服务：

- `IParamDefinitionService`
- `ITestItemService`
- `IStandardService` / `IStandardFamilyService` / `IProcedureProfileService`
- `IBuyerService`
- `ITestItemStandardBindingService`
- `IRequirementPolicyService` / `IApplicabilityPolicyService`
- `IRuleSetPublicationService`
- `IRuleAuthoringApplicationService`
- `IEvaluationRunService`

配置器/适配层应使用这些服务的 Command/DTO/Result，不直接访问聚合根、Repository、DbContext 或 Core。

### 5.2 规则编写与上架

- 规则源：规范 JSON / Structured DTO / DSL（`OdmNx.Host.Authoring`）；
- 流程：Preview → CreateDraft/UpdateSource → Publish → Activate；
- 源文档：`RuleSetAuthoringDocument` 持久化；
- 详见 `docs/11-rule-authoring-injection.md`。

### 5.3 外部配置协议缺口

当前只有运行求值的正式外部 JSON 协议（P8-07）。若 ODM 或其他服务是独立进程且要求只通过 HTTP/JSON 配置 Host，需要补：

- Host Configuration API v1；
- 配置查询/命令 DTO 与 Schema；
- HTTP 端点或统一适配层。

在此之前，跨项目配置只能通过进程内引用 Host.Application，或由消费端自行封装配置 Controller。

## 6. 旧业务 / 外部 Shell 适配模式

推荐模式：

```text
旧业务代码
  → IOdmNxEvaluationPort（只出现 CheckListItem / ConditionPool / ParamSet 等旧类型）
  → 消费端适配器（同时看到旧类型 + Host 契约）
  → IOdmNxEvaluationTransport（P8-07 EvaluationExchangeRequestV1/ResultV1）
  → 进程内实现调用 IEvaluationRunService
  → 未来可替换为 HttpClient 实现
```

要求：

- 端口定义在消费端；
- Host 不反向引用旧 Web 工程；
- `OdmNx.Host.Integration` 不接收旧 Web 类型（除非后续抽取独立 legacy contracts 项目）；
- 适配器映射旧上下文到中性请求，结果映射回旧模型；
- 切换 HTTP 时只替换 transport，不改旧业务调用签名。

## 7. 最小接入清单

1. 目标项目确认 .NET 8+，引用 Host Application/Infrastructure；
2. 配置独立 `OdmNxHost` 连接串并执行 Host 迁移；
3. 准备 Host 配置数据（参数定义、TestItem、Standard、Published/Active 规则集等）；
4. 组合根注册 `AddHostApplicationServices()` / `AddHostInfrastructure(...)`；
5. 运行时通过 `EvaluationExchangeJson` + `IEvaluationRunService` 接入；
6. 旧业务若需解耦，增加消费端端口 + 进程内 transport 适配器；
7. 需要配置/规则上架时，在适配层调用 Host.Application 配置/Authoring 服务；
8. 若未来跨进程，将 transport 切换为 HTTP，并在 Host 侧补 Configuration API。

## 8. 相关文档索引

- `docs/11-rule-authoring-injection.md`：规则编写/DSL/发布
- `docs/14-capability-provider-selection.md`：能力槽位与提供者
- `docs/15-parameter-source-resolution.md`：来源优先级与 Sealed
- `docs/16-condition-visibility-p8-05.md`：条件回流可见性
- `docs/17-evaluation-run-persistence.md`：运行记录与回放
- `docs/18-host-exchange-protocol.md`：P8-07 外部交换协议
- `docs/19-legacy-web-host-integration.md`：旧 Web 宿主接入与适配边界
- `contracts/host-evaluation-exchange.v1.schema.json`：外部交换协议 Schema

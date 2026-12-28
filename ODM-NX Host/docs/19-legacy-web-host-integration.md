# 19 旧 Web 宿主接入 Host（组合根 + 旧端口适配器）

> 状态：**运行时最小接入已实现（2026-12-25）**。旧 Web 宿主不再引用或注册 Core；只作为 Host 消费端，通过旧端口/适配器接入 P8-07 外部交换契约。

## 1. 依赖方向

```text
旧业务代码
  → IOdmNxEvaluationPort（旧类型：CheckListItem / ConditionPool / ParamSet）
  → src/Application/Service/OdmNxAdapter/（旧 Web 工程内适配器，可见旧类型 + Host 契约）
  → IOdmNxEvaluationTransport（P8-07 EvaluationExchangeRequestV1/ResultV1）
  → 进程内 InProcessOdmNxEvaluationTransport → IEvaluationRunService
  → OdmNx.Host.Application → OdmNx.ParamEngine.Core
```

## 2. 已清理的旧直连 Core 引用

- 根 csproj 删除 `ParamEngine.Core / ParamEngine.Application / ParamEngine.Infrastructure` ProjectReference；
- `Program.cs` 删除 `AddParamEngineCoreAdapter` 与旧 ParamEngineAdapter using；
- 删除旧 `src/Application/Service/ParamEngineAdapter/` 中直接引用 `OdmNx.ParamEngine.*` 的实现；
- 删除旧 `IParamEngineHostOrchestrator.cs`，替换为旧类型端口 `IOdmNxEvaluationPort`。

## 3. 组合根接入

根 Web 项目新增 Host 项目引用：

- `ODM-NX Host/src/OdmNx.Host.Application`
- `ODM-NX Host/src/OdmNx.Host.Infrastructure`

`Program.cs` 注册：

```csharp
builder.Services.AddHostApplicationServices();
builder.Services.AddHostInfrastructure(builder.Configuration.GetConnectionString("OdmNxHost")!);
builder.Services.AddOdmNxLegacyAdapter();
```

`appsettings.json` 新增独立连接串 `ConnectionStrings:OdmNxHost`（新库单独建、单独迁移，旧库不变）。

## 4. 旧端口与适配器

- `src/Application/Interface/IOdmNxEvaluationPort.cs`
  - 方法签名只出现旧类型：`CheckListItem`、`ConditionPool`、`ParamSet`；
  - 旧业务代码不感知 Host/Core。
- `src/Application/Service/OdmNxAdapter/`
  - `OdmNxEvaluationAdapter`：旧类型 → `EvaluationExchangeRequestV1` → transport → `EvaluationExchangeResultV1` → `ParamSet`；
  - `IOdmNxEvaluationTransport` + `InProcessOdmNxEvaluationTransport`：进程内调用 `IEvaluationRunService.EvaluateAndStoreAsync`，使用 P8-07 契约 DTO 作为边界；
  - 未来独立部署时只需替换 transport 为 HttpClient 实现，端口与旧业务不变；
  - `AddOdmNxLegacyAdapter()` 注册 DI。
- 映射约定：
  - `TestItemId` / `StandardIds` 从 `CheckListItem` 读取；
  - `ConditionPool.Conditions` 复制为 `Inputs`；
  - `BuyerCode`（或 `BuyerId`）条件映射为 `BuyerId`；
  - 可选 `PackageId` / `SelectedPackageId`、`PackageLineId` / `SelectedPackageLineId` 映射套餐选择；
  - `CheckListItem.CheckListId` 作为 `ExternalReference`；
  - `TraceLevel = Rules`；返回合并 `initialParamSet` 与 Host 产出后的 `ParamSet`。

## 5. 架构守卫

新增 `ArchitectureBoundaryTests`：

- 旧 `src` / `Program.cs` 不得出现 `OdmNx.ParamEngine`；
- 旧 `src` 中 `OdmNx.Host.*` 只允许出现在 `Program.cs`、`src/Application/Service/OdmNxAdapter/`、`src/Web API/OdmNx/`；
- 根 csproj 不得出现 Core ProjectReference；
- Host 各层不得出现 `NX_lims_Softlines` 旧命名空间。

## 6. 暂未包含

- 旧管理页面/规则上架的配置适配器端口（后续按 `IOdmNxRuleAuthoringPort` / `IOdmNxConfigurationPort` 分批接入）；
- 旧业务调用点改为注入 `IOdmNxEvaluationPort` 的替换与影子对比；
- 独立 HTTP transport（当前进程内实现，端口已预留）。

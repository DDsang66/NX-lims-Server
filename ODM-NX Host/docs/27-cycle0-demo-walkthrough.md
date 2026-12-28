# 27 Cycle 0 演示环境初始化与走查

对应阶段：**Cycle 0 后端演示闭合**。
相关文档：`docs/24-host-configuration-shell.md`、`docs/25-p8-11-shadow-comparison.md`、`docs/26-frontend-implementation-guide.md`、`docs/28-port-and-data-mapping-template.md`。

## 1. 目标

在不手工改库的前提下，初始化一套可重复的 ODM-NX Pilling 演示配置，并验证：

1. Host 原生配置（参数、测试项需求、标准/贡献、买家套餐、绑定、策略脚手架、DSL 规则）可一次 Seed 完成；
2. Exchange 单条求值、运行记录、回放、当前配置重评估可走通；
3. 旧业务 `CheckListItem / ConditionPool` 数据可通过 `IOdmNxEvaluationPort` 真实调用 Host（路由模式 + 只读验证入口）；
4. 旧 ParamSet 与新结果可做影子对比；
5. 配置可导出为中性 JSON（Cycle 1/ODM 迁移基线）。

## 2. 前置条件

1. NX-lims-Server 已配置：
   - 旧库连接串 `ConnectionStrings:NX-limsLabCommandSys` / `ConnectionStrings:NX-lims`；
   - 独立 Host 新库连接串 `ConnectionStrings:OdmNxHost`；
2. `OdmNxHost` 数据库已按 `database/schema-v1.sql` 或 EF 迁移创建表结构；
3. NX-lims-Server 已启动（示例：`http://localhost:5051`）；
4. 如需验证旧业务检测单链路，旧库中应存在一条可读取的 `CheckList` 及其 `ConditionPool`（含 `BuyerCode`、套餐选择、纤维成分等条件）。

## 3. 一键 Seed + 求值 + 回放

### 3.1 使用脚本（推荐）

```powershell
# 在 NX-lims-Server 根目录执行
pwsh -File .\Scripts\odm-nx-demo-seed.ps1 -BaseUrl "http://localhost:5051"
```

常用参数：

```powershell
# 跳过回放
pwsh -File .\Scripts\odm-nx-demo-seed.ps1 -BaseUrl "http://localhost:5051" -SkipReplay

# 额外打印 PillingCycle 的参数引用反查
pwsh -File .\Scripts\odm-nx-demo-seed.ps1 -BaseUrl "http://localhost:5051" -ShowReferences
```

脚本会执行：

1. `POST /api/odm-nx/demo/seed`
2. 使用返回的 `suggestedExchangeRequestJson` 调 `POST /api/odm-nx/evaluation/run`
3. 校验 `PillingCycle = 2000`
4. `POST /api/odm-nx/runs/{runId}/replay` 校验 `isMatch = true`
5. 可选 `GET /api/odm-nx/config/references?resourceType=Parameter&key=PillingCycle`

### 3.2 手工等价步骤

```http
POST /api/odm-nx/demo/seed
Content-Type: application/json

{}
```

期望返回：

```json
{
  "isSuccess": true,
  "value": {
    "success": true,
    "steps": [
      { "step": "ParamDefinition:PillingCycle", "status": "created" },
      { "step": "TestItem:PFO_008", "status": "created" },
      { "step": "StandardFamily:ISO-12945", "status": "created" },
      { "step": "Standard:ISO-12945-1", "status": "created" },
      { "step": "Buyer:SFL_NGB_10001", "status": "created" },
      { "step": "RuleSet:ISO-12945", "status": "draft-created" },
      { "step": "RuleSet:ISO-12945:publish", "status": "published" },
      { "step": "RuleSet:ISO-12945:activate", "status": "activated" },
      { "step": "Binding:PFO_008:ISO-12945-1", "status": "created" },
      { "step": "RequirementPolicy:PFO_008-control", "status": "created", "message": "Draft" },
      { "step": "ApplicabilityPolicy:PFO_008-demo-noop", "status": "created", "message": "Draft" }
    ],
    "pillingRuleSetReference": "StandardFamily:ISO-12945@1.0.0",
    "suggestedExchangeRequestJson": "{...}"
  }
}
```

> Seed 可重复执行：已存在的数据会显示 `skipped` / `found` / `active`，不会重复创建。
>
> `RequirementPolicy` 与 `ApplicabilityPolicy` 默认为 `Draft`，不参与主演示求值；`Binding` 为 Active 但未配置 supplement 规则集，同样不影响主演示层计划。

把 `suggestedExchangeRequestJson` 作为请求体调用：

```http
POST /api/odm-nx/evaluation/run
Content-Type: application/json

{ "contractVersion": "1.0", "testItemId": "PFO_008", ... }
```

期望结果要点：

- `success = true`
- `data.outcome = "Completed"`（无额外策略触发时）
- `data.parameters.PillingCycle = 2000`
- `data.validation.status = "Valid"`（或按配置产生的合法人工裁定状态）
- 响应包含 `data.runId`，可用于运行历史、回放、重评估与影子对比。

### 3.3 Seed 创建的数据明细

| 类型 | Key | 关键配置 |
|---|---|---|
| ParamDefinition | `PillingCycle` | Number，单位 `revs`，Active |
| ParamDefinition | `Mode` | String，Active |
| ParamDefinition | `BuyerCode` | String，Active |
| ParamDefinition | `FiberContent` | List，Active |
| TestItem | `PFO_008` | Pilling Resistance，`Base` 需求组；`PillingCycle` RequireInput；`Mode` UseDefault=`Original-Sample Mode` |
| StandardFamily | `ISO-12945` | 默认贡献 `PillingCycle`（priority 10），RuleSetRef=`pillingRuleSetReference`（新环境 `StandardFamily:ISO-12945@1.0.0`；已有旧数据环境自动升版） |
| Standard | `SFL_NB_CFT_10004` | 系统 ID `SFL_NB_CFT_10004`，标准代码 `ISO 12945-1:2020`；归属 `ISO-12945`，贡献 `PillingCycle` |
| Buyer | `SFL_NGB_10001` | 套餐 `PKG-WOVEN` / `PKG-KNIT` 及套餐行 `L-W` / `L-K`；ManualPolicy `PillingCyclePolicy`（OverrideRuleSet → `Buyer:SFL_NGB_10001@1.0.0`） |
| RuleSetPublication | `StandardFamily:ISO-12945@<version>` | 标准族通用规则：Woven=2000，Knit 按纤维类别 14400/7200/10800（不写 BuyerCode 门槛） |
| RuleSetPublication | `Buyer:SFL_NGB_10001@1.0.0` | 买家覆盖规则：`BuyerCode == "SFL_NGB_10001"` 且 Woven Package → 2000 |
| TestItemStandardBinding | `PFO_008` × `ISO-12945-1` | Active，priority 10，无 supplement |
| RequirementPolicy | `PFO_008-control` | TestItem `PFO_008` → 标准族发布快照，Draft |
| ApplicabilityPolicy | `PFO_008-demo-noop` | Global，Parameter `PillingCycle`，条件永不命中，Draft |

## 4. 运行记录 / 回放 / 重评估验证

使用上一步返回的 `runId`：

```http
GET /api/odm-nx/runs?testItemId=PFO_008&externalReference=DEMO-PFO-008-WOVEN&limit=20&offset=0
GET /api/odm-nx/runs/{runId}
GET /api/odm-nx/runs/{runId}/result
POST /api/odm-nx/runs/{runId}/replay
POST /api/odm-nx/runs/{runId}/reevaluate
```

验证点：

- 运行列表返回 `value.items[]` 且 `totalCount >= 1`；
- `/runs/{runId}/result` 返回 Exchange `success=true` 信封；
- `replay` 返回 `value.isMatch = true`、`value.differences = []`；
- `reevaluate` 返回新的 Exchange 成功结果与新的 `runId`（当前 Active 配置重算）。

## 5. 旧业务检测单真实数据验证（CheckListItem / ConditionPool）

### 5.1 旧业务接线方式

`CheckListAppService.CalculateParamAsync` 已改为通过 `IOdmNxCheckListEvaluationRouter` 生成参数，模式由配置控制：

```json
// appsettings.json
"OdmNx": {
  "Evaluation": {
    "Mode": "Legacy"
  }
}
```

| Mode | 行为 |
|---|---|
| `Legacy`（默认） | 仅旧 `ParamGenerationUseCaseService`，不改变既有业务 |
| `Host` | 仅调用 `IOdmNxEvaluationPort`（Host 求值链路） |
| `Shadow` | 旧引擎与 Host 都执行，日志记录参数差异摘要；业务结果仍返回旧引擎 |

生产默认保持 `Legacy`；验证阶段可切到 `Shadow` 做双跑对照，确认一致后再评估切 `Host`。

### 5.2 只读验证入口（无需切换全局模式）

```http
GET /api/odm-nx/legacy-evaluation/mode
POST /api/odm-nx/legacy-evaluation/checklists/{checkListId}/host
```

- `mode` 返回当前路由模式；
- `host` 接口只读加载旧 `CheckList` 与 `ConditionPool`，逐项逐测点调用 `IOdmNxEvaluationPort`（强制 Host 链路），不修改旧检测单；
- 响应结构：

```json
{
  "isSuccess": true,
  "value": {
    "checkListId": "...",
    "channel": "Host",
    "items": [
      {
        "itemId": "...",
        "testItemId": "PFO_008",
        "standardIds": ["ISO-12945-1"],
        "samples": [
          {
            "testPoint": "TP-01",
            "conditionPoolId": "...",
            "success": true,
            "errorCode": null,
            "error": null,
            "parameters": { "PillingCycle": 2000 }
          }
        ]
      }
    ]
  }
}
```

使用真实旧数据前需确认：

1. 旧 `CheckListItem.TestItemId`、`StandardIds` 与 Host 中已配置的主数据 ID 对齐（例如 `PFO_008` / `ISO-12945-1`）；
2. `ConditionPool` 包含 Host 规则需要的条件字段，例如 `BuyerCode`、套餐选择字段（`SelectedPackageId` / `SelectedPackageLineId` 或嵌套 `Manual.SelectedPackage.PackageId/LineId`）、`FiberContent`；
3. Host 侧对应参数定义 Active、规则发布 Active、买家/套餐与请求选择匹配；
4. 旧条件池若使用旧式扁平纤维路径（如 `FiberContent.Polyester`），需先通过适配层转换为 Host 期望的 `FiberContent` 结构（当前适配器直接透传旧 Conditions，遇到不匹配会表现为规则条件 `Unknown`/缺失；按真实样本逐步补充映射）。

## 6. 影子对比验证

从 `/api/odm-nx/runs/{runId}/result` 取 Exchange 成功响应原始 JSON，填入：

```http
POST /api/odm-nx/shadow/compare
Content-Type: application/json

{
  "scenarioId": "PILLING-WOVEN",
  "legacyParameters": { "PillingCycle": 2000, "Mode": "Original-Sample Mode" },
  "legacySourceHints": { "PillingCycle": "Legacy:BuyerFormula" },
  "newResultJson": "{...Exchange 成功响应 JSON 字符串...}"
}
```

期望 `comparedParameterCount`、`matchedParameterCount`、`differences[]` 与 `hasBlockingDifferences` 输出符合预期；`"N/A"` 差异默认识别为 `ExpectedDesignDifference`。

## 7. 配置导出基线

```http
GET /api/odm-nx/config/export
```

返回 `Result<{ exportJson, exportedAtUtc }>`；`exportJson` 是包含主数据、ProcedureProfile、绑定、策略、规则发布快照与可编辑源文档的可读 JSON。可用于：

- 演示前/后配置快照对比；
- 迁移到其他环境前做备份；
- Cycle 2 ODM 数据映射与初始化核对。

## 8. 常见问题

| 现象 | 可能原因 | 处理 |
|---|---|---|
| `HOST_NOT_FOUND` | TestItem/Standard/Buyer/CheckList 不存在 | 先执行 Seed 或核对旧/新 ID |
| `HOST_MISSING_PRODUCER` | 规则/贡献未覆盖需求参数 | 检查标准/标准族贡献、套餐行 RuleSetRef、绑定补充规则 |
| `HOST_CONFIGURATION_CONFLICT` | 多套餐/多生产者冲突 | 检查套餐选择策略与贡献 Priority/IsDefaultProducer |
| `outcome = NeedsManualReview` / `validation.status = NeedsManualReview` | 必填缺失、兜底或来源冲突 | 查看 `validation.items` / `parameterValidations` / `sourceConflicts` |
| `replay.isMatch = false` | 存储快照/输入与当前环境不一致 | 用 `differences[]` 定位；确认未改存储快照源码 |
| Seed 步骤为 `error` | 旧数据冲突或 ID 规范不符 | 查看步骤 message；修正后重复执行 Seed（幂等） |
| 旧检测单 Host 求值 `Unknown`/缺参数 | 旧条件字段名与 Host DSL 不一致 | 按第 5.2 节核对 Conditions 字段结构并补充适配映射 |

## 9. 验收清单

- [ ] Seed 成功且重复执行全部跳过/复用；
- [ ] `DEMO-PFO-008-WOVEN` 求值 `PillingCycle = 2000`；
- [ ] 运行历史可查到该 `runId`，结果/回放/重评估均正常；
- [ ] `GET /config/references?resourceType=Parameter&key=PillingCycle` 返回需求/贡献/发布等引用；
- [ ] `GET /config/export` 返回包含全部配置段与规则源文档的 JSON；
- [ ] 至少一条真实旧 `CheckList` 通过 `legacy-evaluation` Host 入口得到参数结果，或记录字段差异待补映射；
- [ ] 影子对比可产出分类报告。

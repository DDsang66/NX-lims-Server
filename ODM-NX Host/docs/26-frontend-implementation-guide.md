# 26 ODM-NX 前端实现指南（NX-lims-Client / Vue 3）

> 面向对象：`NX-lims-Client`（Vue 3 + Element Plus + Pinia + axios）前端开发。
> 对应后端：旧 Web 宿主 `NX-lims-Server` 的 ODM-NX Shell API（`/api/odm-nx/**`）。
> 相关文档：`docs/11-rule-authoring-injection.md`、`docs/12-pilling-cycle-case-walkthrough.md`、`docs/18-host-exchange-protocol.md`、`docs/20-evaluation-input-contract.md`、`docs/21-p8-08-batch-evaluation.md`、`docs/22-p8-12-na-authorization.md`、`docs/24-host-configuration-shell.md`、`docs/25-p8-11-shadow-comparison.md`。

---

## 1. 目标与边界

本轮前端要实现一个**独立的 ODM-NX 配置与求值中心**，用于走通：

```text
演示 Seed
  → 查看/维护主数据（参数、测试项、标准、标准族、买家、ProcedureProfile）
  → 配置绑定/需求策略/适用性策略
  → 规则工作台（DSL 编写 → 诊断 → Preview → 草稿 → 发布 → 激活）
  → 求值测试（输入契约 → Exchange run / batch → 结果）
  → 运行历史（查询 → 详情 → 确定性回放 → 当前配置重评估）
  → 影子对比（旧 ParamSet 快照 vs 新 Host 结果）
```

必须遵守的边界：

1. **不修改旧配置页的业务语义**：旧 `FormulaConfig / ItemConfig / StructureConfig / RuleConfig / LogicValidation` 等页面继续走旧接口，不接入新 Host。
2. **新规则不来自旧 `ConditionPattern / Formula / ParamRule` 转换**：新规则只在 ODM-NX 规则工作台通过 Host 原生规则源（优先 DSL）创建；`LegacyImported` 会被后端拒绝。
3. 前端只调用旧 Web Shell 暴露的 `/api/odm-nx/**`，**不直接调用 Host 内部服务，不直接访问新库**。
4. 新旧库并行：ODM-NX 配置写入 `OdmNxHost`，旧库配置保持不变。
5. 本轮不改旧 `CheckList` 等业务页面；求值测试先通过独立页面完成。

---

## 2. 现有前端工程约定

`NX-lims-Client` 技术栈：

- Vue 3 + `<script setup>` + Element Plus + Pinia + Vue Router + axios
- `src/views` / `src/Views` 下混合存在历史页面（注意大小写与现有一致）
- 统一请求实例：`src/utils/request.js`
  - 请求拦截器自动附加 `accessToken` 请求头
  - `GET` 参数通过 `qs.stringify(params, { arrayFormat: 'repeat' })` 序列化
- 地址配置：`src/utils/config.js`

```js
// 现有配置：API_BASE 已包含 /api
export const BACKEND_BASE = import.meta.env.VITE_BACKEND_BASE || 'http://localhost:5051'
export const API_BASE = `${BACKEND_BASE}/api`
```

### 2.1 路径注意（非常重要）

因为现有 `request` 实例的 `baseURL` 是 `API_BASE = ${BACKEND_BASE}/api`：

- **使用 `@/utils/request.js` 时**，请求路径必须写 `'/odm-nx/...'`；
- **直接看后端 Controller / Swagger 时**，完整路径是 `/api/odm-nx/...`。

```js
// 正确（通过现有 request）
request.get('/odm-nx/config/param-definitions/search', { params })

// 错误：会变成 http://localhost:5051/api/api/odm-nx/...
request.get('/api/odm-nx/config/param-definitions/search')
```

### 2.2 响应信封有两种

必须在 API 封装层区分，**不要只看 HTTP 状态码**；当前后端逻辑失败通常仍返回 HTTP 200。

#### A. 配置/查询类：旧侧 `Result<T>` 信封

适用于：所有 `/odm-nx/config/**`、`/odm-nx/runs`（列表/详情/回放）、`/odm-nx/shadow/compare`、`/odm-nx/demo/seed`。

```json
{
  "isSuccess": true,
  "value": {},
  "error": null,
  "errorCode": null,
  "errorDetails": null
}
```

失败时：

```json
{
  "isSuccess": false,
  "value": null,
  "error": "Test item 'PFO_008' was not found.",
  "errorCode": "HOST_NOT_FOUND",
  "errorDetails": ["..."]
}
```

#### B. Exchange / Input Contract / Batch 信封

适用于：

- `POST /odm-nx/evaluation/run`
- `POST /odm-nx/evaluation/batch`
- `POST /odm-nx/input-contract`
- `GET /odm-nx/runs/{runId}/result`
- `POST /odm-nx/runs/{runId}/reevaluate`

成功：

```json
{
  "contractVersion": "1.0",
  "success": true,
  "data": {}
}
```

失败：

```json
{
  "contractVersion": "1.0",
  "success": false,
  "error": {
    "code": "HOST_INVALID_REQUEST",
    "message": "...",
    "details": ["..."]
  }
}
```

> 批量接口的外层 `success` 只表示批次受理成功；单个条目成败看 `data.items[].success`。

#### C. 例外：迁移接口

`POST /odm-nx/migration/dry-run` 与 `POST /odm-nx/migration/apply` 直接返回 `LegacyMigrationReport`，不包 `Result` 信封。

---

## 3. 建议目录结构

```text
src/
  api/
    odmNx/
      http.js                  # Result / Exchange 信封解包 + 错误类
      configApi.js             # 主数据 / 规则 / 条件 / 策略 / 引用反查
      evaluationApi.js         # input-contract / run / batch
      runApi.js                # 运行历史 / result / replay / reevaluate
      shadowApi.js             # 影子对比
      demoApi.js               # demo seed / migration
  stores/
    odmNx/
      catalogStore.js          # 候选数据缓存
      ruleWorkbenchStore.js    # 规则编辑状态（草稿、诊断、预览）
      evaluationStore.js       # 最近一次请求/响应/运行
  Views/OdmNx/                 # 或与现有 Views/Config 同级新增目录
    OdmNxLayout.vue
    DemoSeedPage.vue
    ParamDefinitionPage.vue
    TestItemPage.vue
    StandardFamilyPage.vue
    StandardPage.vue
    ProcedureProfilePage.vue
    BuyerPage.vue
    BindingPage.vue
    PolicyPage.vue
    RuleWorkbenchPage.vue
    ConditionEditorPage.vue
    EvaluationWorkbenchPage.vue
    RunHistoryPage.vue
    ShadowComparePage.vue
  components/odmNx/
    ConditionEditor.vue
    DiagnosticsList.vue
    RulePreviewPanel.vue
    EvaluationResultPanel.vue
    JsonEditor.vue
    StatusTag.vue
```

路由建议挂到现有 `MainLayout` 下，并沿用现有 `roleStore` 权限体系。路由名建议统一前缀 `OdmNx*`，避免和旧 `Config` 页面冲突：

```js
// 示例（具体角色 key 以现网 roleStore 为准）
{ path: 'OdmNx/Demo', name: 'OdmNxDemo', component: () => import('@/Views/OdmNx/DemoSeedPage.vue'), meta: { title: 'ODM-NX Demo' } }
{ path: 'OdmNx/Params', name: 'OdmNxParams', component: () => import('@/Views/OdmNx/ParamDefinitionPage.vue'), meta: { title: 'ODM-NX Parameters' } }
// ...
```

---

## 4. API 封装层（直接可落地）

### 4.1 `src/api/odmNx/http.js`

```js
import request from '@/utils/request.js'

export class OdmNxApiError extends Error {
  constructor(message, code = 'HOST_INTERNAL_ERROR', details = []) {
    super(message)
    this.name = 'OdmNxApiError'
    this.code = code
    this.details = details || []
  }
}

/** 解包旧侧 Result<T> */
export async function unwrapResult(promise) {
  const res = await promise
  const body = res.data
  if (!body || body.isSuccess !== true) {
    throw new OdmNxApiError(
      body?.error || 'ODM-NX request failed.',
      body?.errorCode || 'HOST_INTERNAL_ERROR',
      body?.errorDetails || []
    )
  }
  return body.value
}

/** 解包 Exchange / Batch / InputContract 信封，返回 data；同时可通过返回值外层保留原始信封 */
export async function unwrapExchange(promise) {
  const res = await promise
  const body = res.data
  if (!body || body.success !== true) {
    throw new OdmNxApiError(
      body?.error?.message || 'ODM-NX exchange request failed.',
      body?.error?.code || 'HOST_INTERNAL_ERROR',
      body?.error?.details || []
    )
  }
  return body.data
}

/** 需要保留 Exchange 原始信封文本（用于影子对比 newResultJson）时使用 */
export async function callExchangeRaw(url, payload) {
  const res = await request.post(url, payload)
  const body = res.data
  if (!body || body.success !== true) {
    throw new OdmNxApiError(
      body?.error?.message || 'ODM-NX exchange request failed.',
      body?.error?.code || 'HOST_INTERNAL_ERROR',
      body?.error?.details || []
    )
  }
  return { data: body.data, envelopeText: JSON.stringify(body) }
}

export { request }
```

### 4.2 错误处理约定

```js
import { ElMessage } from 'element-plus'
import { OdmNxApiError } from './http'

export function showOdmNxError(err) {
  if (err instanceof OdmNxApiError) {
    // 建议用 ElMessageBox 或通知展示 details（如规则诊断、校验问题）
    ElMessage.error(err.message)
    if (err.details?.length) {
      console.warn(`[${err.code}]`, err.details)
    }
  } else {
    ElMessage.error('网络或服务异常，请稍后重试')
  }
}
```

- 字段错误优先展示 `errorDetails` 列表；
- 稳定错误码：`HOST_INVALID_REQUEST`、`HOST_NOT_FOUND`、`HOST_DOMAIN_RULE_VIOLATION`、`HOST_ALREADY_EXISTS`、`HOST_CONFIGURATION_CONFLICT`、`HOST_MISSING_PRODUCER`、`HOST_INTERNAL_ERROR`；
- Authoring 诊断码：`AUTHORING_JSON_SYNTAX`、`AUTHORING_DTO_INVALID`、`AUTHORING_DSL_SYNTAX`、`AUTHORING_MACRO_NOT_FOUND`、`AUTHORING_MACRO_EXPANSION_ERROR`、`AUTHORING_FORMAT_UNSUPPORTED`、`RULESET_*`、`PARAM_DEFINITION_NOT_FOUND`、`PARAM_DEFINITION_INACTIVE`。

---

## 5. 接口清单

> 下表中的路径是**后端完整 HTTP 路径**。在 `request.js` 里调用时删除 `/api` 前缀即可。

### 5.1 主数据 Catalog：`/api/odm-nx/config`

| 方法 | 路径 | 请求 DTO / 说明 | 响应 |
|---|---|---|---|
| GET | `/param-definitions` | 全量列表（兼容旧调用） | `Result<OdmNxParamDefinitionView[]>` |
| GET | `/param-definitions/search` | `keyword/status/page/pageSize` | `Result<OdmNxPagedResult<OdmNxParamDefinitionView>>` |
| GET | `/param-definitions/{paramName}` | — | `Result<OdmNxParamDefinitionView>` |
| POST | `/param-definitions` | `OdmNxCreateParamDefinitionRequest` | `Result<OdmNxParamDefinitionView>` |
| PUT | `/param-definitions/{paramName}` | `OdmNxUpdateParamDefinitionRequest` | `Result<OdmNxParamDefinitionView>` |
| POST | `/param-definitions/{paramName}/activate` | — | `Result<OdmNxParamDefinitionView>` |
| POST | `/param-definitions/{paramName}/deprecate` | — | `Result<OdmNxParamDefinitionView>` |
| GET | `/test-items` / `/test-items/search` / `/test-items/{id}` | 同上 | `OdmNxTestItemView` |
| POST | `/test-items` | `OdmNxCreateTestItemRequest` | `OdmNxTestItemView` |
| PUT | `/test-items/{testItemId}` | `OdmNxUpdateTestItemRequest` | `OdmNxTestItemView` |
| POST | `/test-items/{id}/status?status=Active` | status 在 query | `OdmNxTestItemView` |
| POST | `/test-items/{id}/requirement-groups` | `OdmNxAddRequirementGroupRequest` | `OdmNxTestItemView` |
| POST | `/test-items/{id}/requirements` | `OdmNxSetTestItemRequirementRequest` | `OdmNxTestItemView` |
| DELETE | `/test-items/{id}/requirement-groups/{groupKey}` | — | `OdmNxTestItemView` |
| DELETE | `/test-items/{id}/requirement-groups/{groupKey}/requirements/{paramName}` | — | `OdmNxTestItemView` |
| GET/POST/PUT | `/standard-families`、`/standard-families/search`、`/standard-families/{id}` | 同通用 CRUD | `OdmNxStandardFamilyView` |
| POST | `/standard-families/{id}/status?status=` | status 在 query | 同上 |
| POST | `/standard-families/{id}/contributions` | `OdmNxSetStandardFamilyContributionRequest` | 同上 |
| DELETE | `/standard-families/{id}/contributions/{paramName}` | — | 同上 |
| GET/POST/PUT | `/standards`、`/standards/search`、`/standards/{id}` | 同通用 CRUD | `OdmNxStandardView` |
| POST | `/standards/{id}/status?status=` | status 在 query | 同上 |
| POST | `/standards/{id}/contributions` | `OdmNxSetStandardContributionRequest` | 同上 |
| DELETE | `/standards/{id}/contributions/{paramName}` | — | 同上 |
| GET/POST/PUT | `/buyers`、`/buyers/search`、`/buyers/{id}` | 同通用 CRUD | `OdmNxBuyerView` |
| POST | `/buyers/{id}/status?status=` | status 在 query | 同上 |
| POST | `/buyers/{id}/packages` | `OdmNxAddBuyerPackageRequest` | 同上 |
| POST | `/buyers/{id}/packages/{packageId}/lines` | `OdmNxAddPackageLineRequest` | 同上 |
| POST | `/buyers/{id}/manual-policies` | `OdmNxAddBuyerManualPolicyRequest` | 同上 |
| DELETE | `/buyers/{id}/packages/{packageId}` | — | 同上 |
| DELETE | `/buyers/{id}/packages/{packageId}/lines/{lineId}` | — | 同上 |
| DELETE | `/buyers/{id}/manual-policies/{policyKey}` | — | 同上 |
| GET/POST/PUT | `/procedure-profiles`、`/procedure-profiles/search`、`/procedure-profiles/{id}` | 同通用 CRUD | `OdmNxProcedureProfileView` |
| POST | `/procedure-profiles/{id}/status?status=` | status 在 query | 同上 |
| POST | `/procedure-profiles/{id}/contributions` | `OdmNxSetProcedureProfileContributionRequest` | 同上 |
| DELETE | `/procedure-profiles/{id}/contributions/{paramName}` | — | 同上 |

#### 下拉候选接口（仅返回 Active）

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/config/candidates/param-definitions?keyword=` | Active 参数定义 |
| GET | `/config/candidates/test-items?keyword=` | Active 测试项 |
| GET | `/config/candidates/standard-families?keyword=` | Active 标准族 |
| GET | `/config/candidates/standards?keyword=` | Active 标准 |
| GET | `/config/candidates/buyers?keyword=` | Active 买家 |
| GET | `/config/candidates/procedure-profiles?keyword=` | Active ProcedureProfile |
| GET | `/config/candidates/rule-sets?scopeType=&scopeKey=&keyword=` | Published / Active 规则发布 |

### 5.2 绑定与策略

| 方法 | 路径 | 请求 / Query | 响应 |
|---|---|---|---|
| GET | `/config/bindings?testItemId=` | 必填 testItemId | `Result<OdmNxBindingView[]>` |
| GET | `/config/bindings/{id}` | Guid | `Result<OdmNxBindingView>` |
| POST | `/config/bindings` | `OdmNxCreateBindingRequest` | `Result<OdmNxBindingView>` |
| PUT | `/config/bindings/{id}` | `OdmNxUpdateBindingRequest` | `Result<OdmNxBindingView>` |
| POST | `/config/bindings/{id}/status?status=` | — | `Result<OdmNxBindingView>` |
| POST | `/config/bindings/{id}/requirements` | `OdmNxSetBindingRequirementRequest` | `Result<OdmNxBindingView>` |
| DELETE | `/config/bindings/{id}/requirements/{paramName}` | — | `Result<OdmNxBindingView>` |
| GET | `/config/requirement-policies?scopeType=&scopeKey=` | 必填 scopeType | `Result<OdmNxRequirementPolicyView[]>` |
| GET/POST/PUT | `/config/requirement-policies`、`/config/requirement-policies/{id}` | `OdmNxCreate/UpdateRequirementPolicyRequest` | `Result<OdmNxRequirementPolicyView>` |
| POST | `/config/requirement-policies/{id}/status?status=` | — | 同上 |
| GET | `/config/applicability-policies?scopeType=&scopeKey=` | 必填 scopeType | `Result<OdmNxApplicabilityPolicyView[]>` |
| GET/POST/PUT | `/config/applicability-policies`、`/config/applicability-policies/{id}` | `OdmNxCreate/UpdateApplicabilityPolicyRequest` | `Result<OdmNxApplicabilityPolicyView>` |
| POST | `/config/applicability-policies/{id}/status?status=` | — | 同上 |

### 5.3 规则工作台与条件编译

| 方法 | 路径 | 说明 |
|---|---|---|
| POST | `/config/rule-sets/preview` | `OdmNxRulePreviewRequest`，不落库；返回 `OdmNxRulePreviewView` |
| POST | `/config/rule-sets/drafts` | `OdmNxCreateRuleDraftRequest`，创建草稿并编译 |
| GET | `/config/rule-sets/{publicationId}/edit` | 读取草稿可编辑源 `OdmNxRuleEditView` |
| PUT | `/config/rule-sets/{publicationId}/source` | `OdmNxUpdateRuleDraftRequest`，重新编译 |
| GET | `/config/rule-sets/{publicationId}` | 查询发布元数据 |
| GET | `/config/rule-sets?scopeType=&scopeKey=&status=` | 发布列表 |
| GET | `/config/rule-sets/search?...` | 分页搜索发布 |
| POST | `/config/rule-sets/{publicationId}/publish?actor=` | Draft → Published |
| POST | `/config/rule-sets/{publicationId}/activate?actor=` | Published → Active（同作用域旧 Active 自动归档） |
| POST | `/config/rule-sets/{publicationId}/archive` | 归档 |
| POST | `/config/conditions/compile` | `{ format, sourceText }` → `OdmNxConditionCompileView` |

### 5.4 求值、输入契约与运行历史

| 方法 | 路径 | 说明 |
|---|---|---|
| POST | `/odm-nx/input-contract` | 输入契约 v1（Exchange 信封） |
| POST | `/odm-nx/evaluation/run` | 单次求值并写入运行记录（Exchange 信封） |
| POST | `/odm-nx/evaluation/batch` | 批量求值（Batch 信封，最多 100 项） |
| POST | `/odm-nx/evaluation/plan` | plan-only 模拟编排（Exchange 信封；只解析计划，不执行普通层、不写运行记录） |
| GET | `/odm-nx/runs?testItemId=&buyerId=&externalReference=&outcome=&validationStatus=&requiresManualReview=&fromEvaluatedAtUtc=&toEvaluatedAtUtc=&limit=&offset=` | `Result<{ items, totalCount }>` |
| GET | `/odm-nx/runs/{runId}` | `Result<OdmNxRunRecordView>` |
| GET | `/odm-nx/runs/{runId}/result` | Exchange 成功信封 JSON（不是 `Result`） |
| POST | `/odm-nx/runs/{runId}/replay` | `Result<OdmNxReplayView>` |
| POST | `/odm-nx/runs/{runId}/reevaluate` | Exchange 成功信封 JSON（基于当前 Active 配置重评估并生成新运行） |

### 5.5 引用反查、影子对比、Demo Seed、迁移

| 方法 | 路径 | 说明 |
|---|---|---|
| GET | `/odm-nx/config/references?resourceType=&key=` | 引用反查；`Result<OdmNxReferenceUsageView>` |
| POST | `/odm-nx/shadow/compare` | 影子对比；`Result<OdmNxShadowComparisonReportView>` |
| POST | `/odm-nx/demo/seed` | 幂等创建 Pilling 演示数据；`Result<OdmNxDemoSeedReport>` |
| POST | `/odm-nx/migration/dry-run` | 旧主数据迁移预演；直接返回 `LegacyMigrationReport` |
| POST | `/odm-nx/migration/apply` | 执行旧主数据迁移；直接返回 `LegacyMigrationReport` |

---

## 6. 枚举与字段约束速查

### 6.1 状态/枚举字符串（请求和响应都用 PascalCase 字符串）

| 枚举 | 可选值 |
|---|---|
| `ParamValueType` | `String` / `Number` / `Boolean` / `Date` / `List` / `Object` |
| `ParamDefinitionStatus` | `Draft` / `Active` / `Deprecated` |
| `TestGroup` | `Physics` / `Wet` / `Flame` / `Fiber` / `Chemistry` |
| `TestItemStatus` / `ScopeStatus` | `Draft` / `Active` / `Deprecated` / `Superseded` / `Pending` / `Archived` |
| `RequirementGroupRole` | `Result` / `Preparation` / `Input` / `Other` |
| `RequirementMissingPolicy` | `RequireInput` / `UseSupplementRule` / `UseDefault` / `FailValidation` |
| `ScopeRole` | `TestMethod` / `Preparation` / `EquipmentProfile` / `BuyerManual` / `Other` |
| `PackageSelectionPolicyMode` | `ExplicitPick` / `Priority` / `EquivalentDedupe` / `ConflictError` |
| `BuyerManualPolicyType` | `RequirementPolicy` / `ApplicabilityPolicy` / `OverrideRuleSet` |
| `RuleSetScopeType` | `Global` / `StandardFamily` / `Standard` / `TestItem` / `Buyer` / `BuyerPackageItem` / `TestItemStandardBinding` / `ProcedureProfile` |
| `RuleSetPublicationStatus` | `Draft` / `Published` / `Active` / `Archived` |
| `ApplicabilityTargetType` | `TestItem` / `Standard` / `RequirementGroup` / `Parameter` |
| `ApplicabilityOutcome` | `Applicable` / `NotApplicable` |
| 规则编写 `format` | `Dsl`（主推） / `StructuredDtoJson`（积木编辑器） / `CanonicalJson`（只读） |
| `EvaluationOutcome` | `Completed` / `ForcedCompleted` / `PartiallyNotApplicable` / `NotApplicable` |
| `ValidationStatus` | `Valid` / `NeedsManualReview` / `Invalid` |
| 影子对比分类 | `LegacyBug` / `NewBug` / `SemanticsToConfirm` / `ExpectedDesignDifference` |

### 6.2 ID 与字段约束

- ID 统一 **Trim + 忽略大小写**；不要在前端自行生成带空格的 ID；
- 常见最大长度：TestItem / Standard / StandardFamily / Buyer / ProcedureProfile / Package / Line / ScopeKey 64；ParamDefinition 128；Publication reference 256；Version 64；
- `rule-sets` 创建后 `version` 参与 `Reference`（例如 `StandardFamily:ISO-12945@1.0.0`），发布后不可变；
- 所有时间字段是 UTC ISO-8601 字符串（如 `2026-12-26T09:00:00Z`），展示时前端转本地时区；
- 分页搜索 `page >= 1`，`pageSize` 范围 `1..200`。

---

## 7. 页面实现细则

### 7.1 通用列表页模式

参数、测试项、标准族、标准、ProcedureProfile、买家、规则发布等列表页统一：

1. 顶部查询：`keyword`、`status`（按资源支持情况）、`page`、`pageSize`；
2. 调 `/search` 接口（不是全量列表），响应 `value.items / totalCount / page / pageSize / totalPages`；
3. `el-table` + `el-pagination`，分页事件重新请求；
4. 操作列：
   - 编辑：打开 Dialog/Drawer；
   - 状态流转：`activate` / `deprecate` 或 `/status?status=`；
   - 删除/移除：先调 `GET /config/references` 做影响提示，再二次确认；
   - 引用字段（参数、标准、标准族、发布快照等）优先用 `candidates/**` 下拉，不要手输；
5. 所有写操作成功后：
   - 刷新当前列表/详情；
   - 清空或刷新对应 Pinia 候选缓存；
   - 用 `ElMessage.success` 反馈。

#### 通用 API 代码示例

```js
// src/api/odmNx/configApi.js
import { request, unwrapResult } from './http'

export const configApi = {
  searchParamDefinitions: (params) =>
    unwrapResult(request.get('/odm-nx/config/param-definitions/search', { params })),
  createParamDefinition: (payload) =>
    unwrapResult(request.post('/odm-nx/config/param-definitions', payload)),
  updateParamDefinition: (paramName, payload) =>
    unwrapResult(request.put(`/odm-nx/config/param-definitions/${encodeURIComponent(paramName)}`, payload)),
  activateParamDefinition: (paramName) =>
    unwrapResult(request.post(`/odm-nx/config/param-definitions/${encodeURIComponent(paramName)}/activate`)),
  deprecateParamDefinition: (paramName) =>
    unwrapResult(request.post(`/odm-nx/config/param-definitions/${encodeURIComponent(paramName)}/deprecate`)),
  // ...其他资源同理
}
```

### 7.2 Demo 页（首个联调页）

路径：`/main/OdmNx/Demo`

功能：

1. `POST /api/odm-nx/demo/seed`（`request.post('/odm-nx/demo/seed')`）
2. 展示返回报告：
   - `value.success`
   - `value.steps[]`：`step / status / message`
   - `value.pillingRuleSetReference`
3. 提供按钮“填入求值测试”：
   - 解析 `value.suggestedExchangeRequestJson`（这是一个 JSON 字符串，需要 `JSON.parse`）
   - 写入 `evaluationStore` 的请求表单草稿
4. 提供“直接求值”按钮：把建议请求发到 `POST /odm-nx/evaluation/run`，展示结果。

**验收点**：新环境点击 Seed 后能看到 `PFO_008`、`ISO-12945`、`ISO-12945-1`、`SFL_NGB_10001`、规则发布 `StandardFamily:ISO-12945@1.0.0`（Active），然后跑 `DEMO-PFO-008-WOVEN` 得到 `PillingCycle = 2000`。

#### 7.2.1 Demo 页演示说明文案建议（前端改进文档项）

Demo 页是给业务/方法人员演示的第一屏，建议在页面上直接加上说明，避免用户"不知道这些数据是什么、点完会发生什么"。建议内容如下（可做成 `el-alert` + 折叠面板/步骤条）：

**页头说明（`el-alert type="info"`）**

> 本页面用于一键初始化 Pilling（起球）演示配置并跑通全链路：
> 参数定义 → 测试项需求 → 标准族/标准 → 买家套餐 → 规则编写/发布 → 求值 → 结果与 Trace。
> 初始化只写入独立的新库 `OdmNxHost`，不影响旧系统数据；重复点击 Seed 会跳过已存在的项。

**演示对象速览（卡片/描述列表）**

| 演示对象 | 值 | 说明 |
|---|---|---|
| 测试项 TestItem | `PFO_008`（Pilling Resistance / 织物起球） | 需求组 `Base` 要求 `PillingCycle`（必填）、`Mode`（缺失时默认 `Original-Sample Mode`） |
| 参数定义 | `PillingCycle`（Number/revs）、`Mode`（String）、`BuyerCode`（String）、`FiberContent`（List） | `PillingCycle` 是计算产出；`Mode` 是需求项；`BuyerCode`/`FiberContent` 是规则条件使用的外部输入字段（不会出现在计算结果里） |
| 标准族 / 标准 | `ISO-12945` / `ISO-12945-1` | 标准族挂规则集并声明贡献 `PillingCycle`；选中标准 `ISO-12945-1` 会自动带上所属标准族的规则层 |
| 买家 / 套餐 | `SFL_NGB_10001`；`PKG-WOVEN`（`Woven Package`）/ `PKG-KNIT`（`Knit Package`） | 套餐行 `L-W` / `L-K` 目标都是 `PFO_008` |
| 规则集 | `pillingRuleSetReference`（当前为 `StandardFamily:ISO-12945@1.0.0`，以接口返回为准） | 按 `BuyerCode`、`Manual.SelectedPackage.MenuName`、`FiberContent` 类别占比算 `PillingCycle` |

**规则计算规则（可折叠）**

> - Woven Package → `PillingCycle = 2000`
> - 其他套餐：按纤维类别 `Plant / Animal / Synthetic+ManMade` 合计占比最大者 → `14400 / 7200 / 10800`
> - 都没有命中 → 结果为缺失，由需求验收标记并转人工裁定
> - `Mode` 不在规则里，由测试项需求 `UseDefault = "Original-Sample Mode"` 补齐

> 注意：若后端实施 `docs/30` 的规则作用域拆分，文案中不要写死只有一条规则集，应同时说明"标准族通用规则 + 买家 `SFL_NGB_10001` 覆盖规则"并用返回的 `steps` / `pillingRuleSetReference` 动态展示。

**操作步骤提示（步骤条/按钮 tooltip）**

1. 点击 **Seed**：调用 `POST /api/odm-nx/demo/seed`，按返回的 `steps` 展示每一步状态（`created / skipped / published / activated` 等），成功后可展开查看已创建对象；
2. 点击 **填入求值测试**：把 `suggestedExchangeRequestJson` 解析后填入求值表单（会切到 Evaluation 页）；
3. 点击 **直接求值**：直接调用 `evaluation/run` 并展示结果；
4. 结果重点看三块：
   - `parameters.PillingCycle` 与 `parameters.Mode`；
   - `validation.items`（需求验收，观察 `Mode` 为 `FilledByDefault`、`PillingCycle` 为 `SatisfiedByRule`）；
   - `layerExecutions[].ruleTraces`（哪条规则命中、哪条未命中）。

**详情/排障指引（链接到对应页面）**

- 想看配置对象：点击进入 Parameters / Test Items / Standard Families / Standards / Buyers / Bindings / Policies；
- 想看规则内容与发布状态：进入 Rule Workbench，按 `ScopeType=StandardFamily`、`ScopeKey=ISO-12945` 查找；
- 想看/回放本次结果：进入 Run History，用返回的 `runId` 查详情或点"确定性回放"；
- 想验证旧检测单数据：在 Evaluation 或 legacy-evaluation 页面按需使用（若启用）。

**常见问题（折叠面板）**

- **为什么参数定义里有 `BuyerCode`、`FiberContent`？**
  它们是规则条件引用的**外部输入字段**，登记在参数定义里是为了输入契约能给出类型/展示名并消除未声明警告，不是计算结果。
- **为什么改了规则没生效？**
  规则要经过草稿 → `Publish` → `Activate`；只有 `Published/Active` 的快照会被运行期使用，草稿状态的需求策略/适用性策略也不会生效。
- **为什么没有算出 `PillingCycle`？**
  检查：请求是否传了 `BuyerCode` 与 `FiberContent`、套餐是否匹配（`MenuName` 是否 Woven）、规则集是否已激活、是否缺少输出参数定义。
- **Seed 重复执行会不会重复建数据？**
  不会：已存在的参数/测试项/标准/买家/规则集会跳过（返回 `skipped` / `found`）。

> 以上文案为建议内容，前端可按实际页面风格精简；所有字段/步骤展示应以接口返回为准，不写死 `steps` 数量与规则集引用。

### 7.3 参数定义页 `ParamDefinitionPage`

表格列：`paramName`、`displayName`、`valueType`、`unit`、`precision`、`status`、`updatedAtUtc`、操作。

表单字段：

- 创建：`paramName`、`valueType`、`displayName`、`description`、`unit`、`precision`、`allowedValues`
- 编辑：`valueType`、`displayName`、`description`、`unit`、`precision`、`allowedValues`（`paramName` 不可修改）
- `allowedValues` 建议用 JSON 数组编辑器或“标签输入 + 类型转换”：
  - `String`：字符串数组
  - `Number`：数字数组
  - `Boolean`：布尔数组

操作流程：

```text
创建(Draft) → 编辑 → 启用(Active) → 可被需求/贡献/规则引用
                         ↘ 废弃(Deprecated)（先做引用反查）
```

注意事项：

- 规则目标参数必须已 `Active`，否则规则创建/更新会报 `PARAM_DEFINITION_NOT_FOUND` / `PARAM_DEFINITION_INACTIVE`；
- 已废弃的参数不可编辑、不可再被新配置引用；启停前建议调：
  `GET /api/odm-nx/config/references?resourceType=Parameter&key=PillingCycle`。

### 7.4 测试项页 `TestItemPage`

表格列：`testItemId`、`nameEn`、`nameChn`、`group`、`isFeasible`、`status`、需求组数量、操作。

主表单：

- 基本信息：`testItemId`、`nameEn`、`nameChn`、`description`、`group`（`Physics/Wet/Flame/Fiber/Chemistry`）、`isFeasible`
- 状态：`Draft` → `Active`（`POST /test-items/{id}/status?status=Active`）

需求组/需求子表（展开行或 Drawer）：

- 新增需求组：
  ```json
  {
    "groupKey": "Base",
    "displayName": "Base",
    "role": "Result",
    "activationConditionJson": null,
    "requiredCapabilities": []
  }
  ```
  - `activationConditionJson` 建议先用条件编辑器编译 DSL 后填入（见 7.9）；
  - **当前限制**：后端未暴露“更新需求组”接口，激活条件只在创建需求组时提交；需要修改时先删除需求组再重建（若删除受限制，先确认引用情况）。
- 新增/更新需求：
  ```json
  {
    "groupKey": "Base",
    "paramName": "PillingCycle",
    "isRequired": true,
    "missingPolicy": "RequireInput",
    "defaultValue": null,
    "sourcePreference": null,
    "isSealed": false,
    "sourcePrecedence": null,
    "isEligibleAsCondition": true
  }
  ```
  - `paramName` 下拉来自 `GET /config/candidates/param-definitions`；
  - `missingPolicy = UseDefault` 时 `defaultValue` 必填（按参数类型转换）；
  - `missingPolicy = UseSupplementRule` 时运行期会要求绑定补充规则集满足；
  - `sourcePrecedence` 可选值：`RequestInput / ControlRule / BuyerManualOverride / BuyerPackageRule / StandardRule / SupplementRule / RequirementDefault`；
  - `isSealed` / `isEligibleAsCondition` 在高级配置区域展示，配 tooltip 解释。

### 7.5 标准族 / 标准 / ProcedureProfile 页

三个页面结构类似：

- 基础字段：
  - StandardFamily：`standardFamilyId`、`name`、`description`、`ruleSetRef`、`status`、`providedCapabilities`、`sourcePriority`
  - Standard：`standardId`（系统 ID，如 `SFL_NB_CFT_10004`）、`standardCode`（人工标准代码，如 `ISO 12945-1:2020`）、`name`、`familyId`（下拉标准族，可空）、`description`、`ruleSetRef`、`status`、`providedCapabilities`、`sourcePriority`
  - ProcedureProfile：`procedureProfileId`、`name`、`description`、`ruleSetRef`、`status`、`providedCapabilities`、`sourcePriority`
  - 三个作用域均已**移除 `role` 字段**（后端 2026-12-27 已实施；前端请求中残留 role 字段会被忽略，页面不再展示/校验 role）
- 参数贡献（`ProvidedParameters`）子表，可增/删：
  ```json
  {
    "paramName": "PillingCycle",
    "isDefaultProducer": true,
    "priority": 10,
    "requiredInputs": ["Mode"],
    "isSealed": false,
    "isEligibleAsCondition": true
  }
  ```
  - `paramName` 用 Active 参数候选下拉；
  - `requiredInputs` 用 Active 参数候选多选；
  - `ruleSetRef` 用 `candidates/rule-sets` 选择（Published / Active），也可以手动输入引用，但强烈建议下拉。
- 状态流转：`POST /standard-families/{id}/status?status=Active` 等；
- 删除贡献：`DELETE .../contributions/{paramName}`，删除前用引用反查/贡献说明确认。

### 7.5.1 管理界面合并建议：标准族 + 标准（讨论项，未实现）

> 本节为前端交互优化建议，后端聚合与 API 暂不变更；待确认后再排期。

**问题**：`StandardFamily` 与 `Standard` 的字段、贡献、能力、规则集引用配置几乎一致（`name / description / role / ruleSetRef / status / providedCapabilities / sourcePriority / contributions`），拆成两个独立页面后用户容易困惑"该配族还是配标准"、"为什么标准里还要再配一遍规则"。

**建议：后端模型保留，前端合并为一个"标准管理"页面**（主从结构 / 左右布局）：

```text
标准管理
├─ 左侧：标准族列表（可搜索、显示状态；含"未归属标准族"分组）
│    └─ 选中后右侧显示族详情
└─ 右侧：
     ├─ 标准族配置区（共享配置）
     │    - 基础信息、状态、规则集引用（RuleSetRef）、能力、参数贡献
     ├─ 该族下的标准列表
     │    - 表格：StandardCode / 名称 / 状态 / 是否自带 RuleSetRef / 是否自带贡献
     └─ [新建标准] 按钮
          └─ 弹窗/抽屉：标准族下拉（默认当前族，可选"不归属标准族"）、标准编码/名称/描述/状态
```

**操作约定**：

1. **先建标准族，再在其下建标准**：新建标准时标准族用下拉选择（默认带出当前族；也允许选"不归属标准族"创建独立标准）；
2. **族级配置只配一次**：规则集引用、参数贡献、能力通常挂在标准族上（多个标准共享）；标准层只在确有差异时配置自己的 `ruleSetRef` / 贡献 / 能力；
3. **标准不需要重复填族配置**：运行期选中标准后，只要 `standard.familyId` 指向的族有 `RuleSetRef`，族规则层会自动加入计划，前端在标准详情可提示"继承自标准族：XXX"；
4. **新建/编辑标准**表单字段：系统 `standardId`（不可编辑，如 `SFL_NB_CFT_10004`）+ 人工 `standardCode`（可编辑，如 `ISO 12945-1:2020`）、名称、所属标准族、描述、状态；标准层规则集/贡献做折叠高级区；
5. **前置依赖**：需求组/标准绑定/策略下拉选择标准时，显示"标准编码 + 名称（所属族）"更易辨认。

**不建议**：直接合并后端 `StandardFamily` / `Standard` 为一个聚合（涉及绑定、策略、作用域键、`RuleSetRef` 与迁移的大改，收益有限）；先在 UI 层合并为主从页面。

**与模型清理项的关系**（`docs/29` 第 10、11 节）：标准族/标准/`ProcedureProfile` 的 `role` 已于 2026-12-27 移除；`StandardId` 与 `StandardCode` 已分离；页面字段按新模型展示，不再显示角色列。

**`ProcedureProfile` 页面同步优化（后端口径见 `docs/29` 第 10 节）**：

- `ProcedureProfile.Role` 当前基本冗余（类型已是设备/程序配置，默认 `EquipmentProfile`，运行期仅区分 Preparation/EquipmentProfile 与其它）；
- `role` 字段已移除（后端 2026-12-27）；前端直接去掉该字段/列即可；
- ProcedureProfile 配置内容：`procedureProfileId`、`name`、`description`、`ruleSetRef`、`status`、`providedCapabilities`、`sourcePriority`、参数贡献（无 role）。

**前端验收要点（待实施后）**：

- [ ] 标准族列表 + 族下标准列表在同一页面完成，新建标准通过标准族下拉（或当前族）创建；
- [ ] 族级规则集/贡献配置一次即可被族内标准共享（标准层留空时运行生效）；
- [ ] 独立标准（无标准族）仍可创建与配置；
- [ ] 现有 `/standard-families/**` 与 `/standards/**` 接口不变，页面可复用现有 API；
- [ ] 标准下拉展示编码+名称（+族），不要求用户记忆 `scopeKey`。

### 7.6 买家页 `BuyerPage`

主表单：

- `buyerId`（业务编码，建议如 `SFL_NGB_10001`）、`name`、`description`、`defaultPackageSelectionPolicy`
  - 策略枚举：`ExplicitPick / Priority / EquivalentDedupe / ConflictError`（默认 `ConflictError`）。

子区域：

1. **套餐列表**（来自详情 `buyer.packages`）
   - 新增套餐：
     ```json
     { "packageId": "PKG-WOVEN", "menuName": "Woven Package", "packageCode": "W", "version": "1.0", "status": "Draft" }
     ```
   - 删除套餐：`DELETE /buyers/{id}/packages/{packageId}`
2. **套餐行**（每个套餐的 `lines`）
   - 新增套餐行：
     ```json
     {
       "packageId": "PKG-WOVEN",
       "lineId": "L-W",
       "testItemId": "PFO_008",
       "standardFamilyId": null,
       "standardId": null,
       "ruleSetRef": "StandardFamily:ISO-12945@1.0.0",
       "priority": 10,
       "isDefault": false,
       "description": null
     }
     ```
   - 目标字段（`testItemId / standardFamilyId / standardId`）至少配置一个；`ruleSetRef` 通过 `candidates/rule-sets` 选择；
   - 删除套餐行：`DELETE /buyers/{id}/packages/{packageId}/lines/{lineId}`
3. **Manual Policies**
   - 新增：
     ```json
     {
       "policyKey": "manual-pilling",
       "policyType": "OverrideRuleSet",
       "ruleSetRef": "StandardFamily:ISO-12945@1.0.0",
       "targetScope": "PFO_008",
       "targetParameters": ["PillingCycle"],
       "isEnabled": true
     }
     ```
   - 删除：`DELETE /buyers/{id}/manual-policies/{policyKey}`
4. **注意**：当前后端没有提供“更新套餐/更新套餐行/更新 manual policy”的独立接口；需要修改时删除后重建，或重新创建买家。

### 7.7 绑定页 `BindingPage`

- 列表必须先选 TestItem（`GET /config/bindings?testItemId=PFO_008`）；
- 创建：
  ```json
  {
    "testItemId": "PFO_008",
    "standardId": "ISO-12945-1",
    "standardFamilyId": null,
    "supplementRuleSetRef": "StandardFamily:ISO-12945@1.0.0",
    "producerPreference": null,
    "priority": 10,
    "status": "Draft",
    "effectiveDateUtc": null,
    "capabilityBindings": [
      { "capability": "WashProvider", "providerReference": "ISO-6330" }
    ]
  }
  ```
  - `standardId` 与 `standardFamilyId` 二选一；
  - `supplementRuleSetRef` / `capabilityBindings.providerReference` 用候选规则集或标准下拉；
- 更新：`PUT /config/bindings/{id}`，注意传完整字段（不是 PATCH）；
- 状态：`POST /config/bindings/{id}/status?status=Active`；
- 绑定额外需求：`POST /config/bindings/{id}/requirements`，字段同 TestItem requirement，但路由传 `id`，body 可省略 `bindingId`；删除 `DELETE /config/bindings/{id}/requirements/{paramName}`。

### 7.8 需求策略 / 适用性策略页 `PolicyPage`

**前端改进项：`scopeType` 下拉按策略类型只显示有效选项**（避免配了不生效的作用域）。

> 后端口径（2026-12-27 已实现）：`RequirementPolicy` 创建时仅接受 `Global / TestItem / Buyer`，其他作用域返回 `HOST_DOMAIN_RULE_VIOLATION`（`REQUIREMENT_POLICY_SCOPE_TYPE_UNSUPPORTED`）；`ApplicabilityPolicy` 拒绝 `ProcedureProfile`。

两类策略运行期实际加载的作用域不同：

#### RequirementPolicy

- 只允许/显示：`Global / TestItem / Buyer`
- `scopeKey`：`Global` 留空；`TestItem` 填测试项编码（如 `PFO_008`）；`Buyer` 填买家编码（如 `SFL_NGB_10001`）
- **不要显示** `Standard / StandardFamily / BuyerPackageItem / TestItemStandardBinding / ProcedureProfile`——控制层编排只收集 Global / TestItem / Buyer 三个作用域，其他类型即使保存也不会生效。

创建请求示例：

```json
{
  "policyKey": "control-pilling",
  "scopeType": "TestItem",
  "scopeKey": "PFO_008",
  "ruleSetPublicationId": "00000000-0000-0000-0000-000000000000",
  "isEnabled": true
}
```

- `ruleSetPublicationId` 必须用已存在的 Publication Guid（从 `GET /config/rule-sets` 或候选列表取 `id`）；
- 创建后通过 `/status?status=Active` 启用；
- 列表查询：`GET /config/requirement-policies?scopeType=TestItem&scopeKey=PFO_008`。

#### ApplicabilityPolicy

- 只允许/显示：`Global / TestItem / Buyer / Standard / StandardFamily / BuyerPackageItem / TestItemStandardBinding`
- `scopeKey` 填法：
  - `Global`：留空；
  - `TestItem` / `Buyer` / `Standard` / `StandardFamily`：对应编码/ID；
  - `BuyerPackageItem`：`${packageId}:${lineId}`（未指定行可用 `${packageId}:*`）；
  - `TestItemStandardBinding`：`${testItemId}:${standardOrFamilyId}`；
- **不要显示** `ProcedureProfile`（当前适用性解析未扩展该作用域）。

场景：配置 N/A 规则（不适用）。创建请求：

```json
{
  "policyKey": "na-pilling",
  "scopeType": "Global",
  "scopeKey": null,
  "targetType": "Parameter",
  "targetKey": "PillingCycle",
  "conditionJson": "{\"$type\":\"exists\",\"value\":{\"$type\":\"field\",\"path\":\"Mode\"}}",
  "outcome": "NotApplicable",
  "reasonCode": "PILLING_EXCLUDED",
  "reasonText": "Mode excludes pilling",
  "version": "1.0"
}
```

- 界面不要让用户手写 `conditionJson`：提供条件编辑器，调 `/config/conditions/compile` 得到 `conditionJson`；
- `targetType`：`TestItem / Standard / RequirementGroup / Parameter`；
- `outcome`：`Applicable`（强制适用）或 `NotApplicable`（N/A）；
- 通常用 `NotApplicable`；`Applicable` 用于策略层强制适用；
- 创建后 `status` 为 Draft，需 `POST /config/applicability-policies/{id}/status?status=Active` 才参与运行期；
- 列表：`GET /config/applicability-policies?scopeType=...&scopeKey=...`。

**前端交互建议**：

- 切换/打开对话框时先确定策略类型，再用 `REQUIREMENT_SCOPE_TYPES` / `APPLICABILITY_SCOPE_TYPES` 过滤 `scopeType` 下拉；切换策略类型时若当前 `scopeType` 不在新列表内，自动重置为 `Global`；
- `scopeKey` 输入框按当前 `scopeType` 切换占位提示与候选下拉（TestItem/Buyer/Standard/StandardFamily 用各自候选；`BuyerPackageItem`、`TestItemStandardBinding` 用拼接格式提示）；
- 编辑历史数据时若发现 `scopeType` 不在当前策略类型的有效列表中，显示只读警告："该作用域对当前策略类型不生效，建议改为 Global / TestItem / Buyer"；
- 保存前做前端校验（如 RequirementPolicy 选了不支持的 scopeType 直接阻止提交）。

### 7.9 条件编辑器（复用组件）

用于两处：

1. TestItem 需求组激活条件（`activationConditionJson`）
2. ApplicabilityPolicy 条件（`conditionJson`）

推荐交互：

- 主输入框：条件 DSL 文本，支持常见表达式（`and / or / not`、比较、`in`、`exists / isMissing / isNull / isEmpty`、`any / all / between / let`）；
- 点击“编译”调：

```http
POST /api/odm-nx/config/conditions/compile
Content-Type: application/json

{
  "format": "Dsl",
  "sourceText": "BuyerCode == \"SFL_NGB_10001\" and PillingCycle >= 2000"
}
```

返回：

```json
{
  "isSuccess": true,
  "value": {
    "isValid": true,
    "conditionJson": "{\"$type\":\"and\",...}",
    "description": "BuyerCode equals ...",
    "diagnostics": []
  }
}
```

- 校验失败时按 `diagnostics[].line / column` 标红并提示；
- 编译成功后可折叠展示“可读描述 + 规范 JSON（只读）”，保存到目标表单时使用 `conditionJson`；
- 支持切换 `CanonicalJson` 回显/校验（只读/调试用途，不作为主编辑格式）。

### 7.10 规则工作台 `RuleWorkbenchPage`

核心闭环：

```text
选择作用域(scopeType/scopeKey) + 版本
  → 编辑 DSL / 上传模板
  → Preview（实时错误 + 可读描述 + 样例参数）
  → 创建草稿（Draft）
  → GET edit 回显
  → 修改源 → PUT source 重新编译
  → Publish（Published）
  → Activate（Active）
  → Archive（可选）
```

#### 列表

- 数据源：`GET /api/odm-nx/config/rule-sets/search?scopeType=&scopeKey=&status=&keyword=&page=1&pageSize=20`
- 列：`id`、`reference`、`scopeType`、`scopeKey`、`version`、`status`、`contentHash`、`publishedBy`、`activatedBy`、`updatedAtUtc`
- 状态过滤：`Draft / Published / Active / Archived`。

#### Preview（不落库）

```http
POST /api/odm-nx/config/rule-sets/preview

{
  "format": "Dsl",
  "sourceText": "ruleset version \"1.0.0\" schemaVersion \"1.0\"\nrule R1 priority 10 stopOnMatch true\nwhen BuyerCode == \"SFL_NGB_10001\"\nthen { PillingCycle = 2000 }",
  "templateText": null,
  "conditions": {
    "BuyerCode": "SFL_NGB_10001",
    "Manual": { "SelectedPackage": { "MenuName": "Woven Package" } },
    "FiberContent": [{ "Name": "Polyester", "Category": "Synthetic", "Percent": 100 }]
  },
  "sourceSchemaVersion": "1.0"
}
```

响应重点：

- `isValid`
- `canonicalJson` / `contentHash`
- `diagnostics[]`（`code / severity / message / line / column / path / ruleId`）
- `descriptions[]`（规则/条件/动作可读描述）
- `parameters`（样例输入执行后的参数值）
- `ruleTraces[]`（命中情况、匹配原因、赋值参数）

前端实现建议：

- 用 `el-alert`/红绿标签展示 `isValid`；
- 诊断列表支持点击跳到编辑器 `line/column`；
- `descriptions` 展示为只读卡片，帮助业务核对规则语义；
- `parameters` 和 `ruleTraces` 用表格展示，方便配置人员确认。

#### 创建草稿

```json
{
  "scopeType": "StandardFamily",
  "scopeKey": "ISO-12945",
  "version": "1.0.0",
  "schemaVersion": "1.0",
  "format": "Dsl",
  "sourceText": "ruleset version \"1.0.0\" ...",
  "templateText": null,
  "sourceSchemaVersion": "1.0"
}
```

- 成功后保存返回的 `publication.id`；
- `scopeType = Global` 时 `scopeKey` 留空/null；
- `version` 参与唯一引用，建议递增如 `1.0.0`、`1.0.1`；同一作用域同一版本不能重复创建。

#### 编辑 / 更新源

- 打开草稿：`GET /api/odm-nx/config/rule-sets/{publicationId}/edit`
  - 回显 `format / sourceText / templateText`
- 保存修改：`PUT /api/odm-nx/config/rule-sets/{publicationId}/source`

```json
{
  "format": "Dsl",
  "sourceText": "...",
  "templateText": null,
  "sourceSchemaVersion": "1.0"
}
```

- 仅 `Draft` 可修改；已发布/已激活不可改源，需要新建版本；
- 更新也会重新编译并执行静态/语义校验（目标参数必须 Active）。

#### 发布 / 激活 / 归档

- 发布：`POST /api/odm-nx/config/rule-sets/{id}/publish?actor={当前用户标识}`；
- 激活：`POST /api/odm-nx/config/rule-sets/{id}/activate?actor={当前用户标识}`；
- 后端操作者解析优先级：显式 `actor` query → 登录用户 `name` claim → `X-Actor` 请求头；建议前端仍显式传入当前用户标识；
- 归档：`POST /api/odm-nx/config/rule-sets/{id}/archive`；
- `actor` 建议由前端从登录用户/store 取，URL 编码；
- 激活成功后同作用域旧 Active 自动归档；界面在激活前提示影响。

#### 规则源格式定位

| format | 前端定位 |
|---|---|
| `Dsl` | **主编辑器**：面向配置/方法人员，带行列诊断与 Preview |
| `StructuredDtoJson` | 积木/表单编辑器中间格式（与 Core AST 同构） |
| `CanonicalJson` | 只读审计/复制/对比，不开放人工编辑 |
| `LegacyImported` | 后端拒绝，前端不要提供入口 |

### 7.11 求值测试页 `EvaluationWorkbenchPage`

建议左右栏：左侧请求表单，右侧结果面板。

#### Step 1：配置请求上下文

- `testItemId`：`candidates/test-items` 下拉；
- `standardIds`：`candidates/standards` 多选（标准族由标准带出）；
- `buyerId`（可选）：`candidates/buyers`；
- `packageSelections`（可选）：从选中买家的 packages/lines 中选；
- `capabilitySelections`（可选）：`[{ capability, providerReference }]`；
- `traceLevel`：`Rules`（默认）/`None`；
- `externalReference`：外部关联号（如 `DEMO-PFO-008-WOVEN`）。

#### Step 2：拉取输入契约（强烈建议）

```http
POST /api/odm-nx/input-contract

{
  "contractVersion": "1.0",
  "testItemId": "PFO_008",
  "standardIds": ["ISO-12945-1"],
  "buyerId": "SFL_NGB_10001",
  "packageSelections": [{ "packageId": "PKG-WOVEN", "lineId": "L-W" }],
  "capabilitySelections": []
}
```

响应 `data` 中：

- `fields[]`：每个字段有 `path / source / valueType / displayName / unit / allowedValues / precision / required / conditionallyRequired / missingPolicy / defaultValue / usedBy / producedBy`；
- `requirementGroups[]`：需求组及激活条件输入；
- `diagnostics[]`：输入契约诊断（如未声明字段 Warning）。

渲染规则：

- `source = ExternalInput`：可编辑；若 `required` 标 *，`conditionallyRequired` 显示提示；按 `valueType` 渲染控件，`allowedValues` 渲染下拉；
- `source = HostInjected / PolicyDerived / LayerOutput`：只读展示，说明来源，不放入 `inputs`；
- 字段路径含 `.`（如 `FiberContent.Category`）时，建议按根字段分组展示，或提示用户以结构化 JSON 编辑 `inputs`；
- 常用数组对象（如 `FiberContent`）可以单独做表格编辑器，输出数组对象写入 `inputs["FiberContent"]`。

#### Step 3：执行单条求值

```http
POST /api/odm-nx/evaluation/run

{
  "contractVersion": "1.0",
  "testItemId": "PFO_008",
  "standardIds": ["ISO-12945-1"],
  "buyerId": "SFL_NGB_10001",
  "packageSelections": [{ "packageId": "PKG-WOVEN", "lineId": "L-W" }],
  "inputs": {
    "BuyerCode": "SFL_NGB_10001",
    "FiberContent": [{ "Name": "Polyester", "Category": "Synthetic", "Percent": 100 }]
  },
  "capabilitySelections": [],
  "applicabilityOverrides": [],
  "traceLevel": "Rules",
  "externalReference": "DEMO-PFO-008-WOVEN"
}
```

**结果展示面板**（`data`）：

- 头部：`runId`（用于后续运行历史/回放/影子对比）、`outcome`、`validation.status`、`validation.requiresManualReview`；
- 参数结果表格：`parameters`（参数名 → 值）；`"N/A"` 明确标注为不适用；
- 校验区：
  - `validation.items[]`：需求验收项（`status / missingPolicy / source / value / message`）；
  - `validation.parameterValidations[]`：参数定义校验结果；
  - `validation.sourceConflicts[]`：来源冲突；
- 来源/层级：
  - `parameterResolutions[]`：候选来源链、选中的 `sourceLayerKey / ruleSetReference`；
  - `layerExecutions[]`：每层执行情况；
  - `plan`：计划层、需求、隐藏条件参数、能力提供方决策；
  - `applicabilityDecisions[]`：N/A/强制适用决策（含授权审计字段）；
  - `packageSelections[]`：套餐选择结果；
  - `diagnostics[]`：运行诊断（含 `code / severity / message`）。
- 提供“查看原始响应 JSON”折叠面板，方便联调。

#### 模拟编排（plan-only，配置排查）

```http
POST /api/odm-nx/evaluation/plan
Content-Type: application/json

{ "contractVersion": "1.0", "testItemId": "PFO_008", "standardIds": ["ISO-12945-1"], "buyerId": "SFL_NGB_10001", "packageSelections": [{ "packageId": "PKG-WOVEN", "lineId": "L-W" }], "inputs": { "...": "..." } }
```

返回 Exchange 成功信封，`data` 为 `EvaluationPlanPreview`：

- `outcome`、`packageSelections`、`applicabilityDecisions`；
- `plan`：完整 `EvaluationPlanSnapshot`（各层顺序/依赖/需求/能力决策/隐藏条件参数/诊断）；
- `controlOutputs`：控制层实际产出的输出（仅控制层执行；普通层不会执行）；
- `diagnostics`、`previewedAtUtc`。

适合在配置页“为什么某层没进计划 / 需求组没激活”时排查，不产生运行记录。

#### 适用性强制覆盖（高级/受限功能）

`applicabilityOverrides` 示例：

```json
[
  {
    "targetType": "Parameter",
    "targetKey": "PillingCycle",
    "forceApplicable": true,
    "reasonCode": "SUPERVISOR_OVERRIDE",
    "reasonText": "Manual override approved",
    "authorizationReference": "AUTH-2026-001",
    "isAuthorized": true
  }
]
```

- 普通配置角色不建议开放此区域；
- 未授权/缺少授权凭证时，运行结果会保留诊断 `APPLICABILITY_OVERRIDE_UNAUTHORIZED`，不要前端自行伪造授权结论；
- 授权字段与审计展示见 `docs/22-p8-12-na-authorization.md`。

#### 批量求值（可选）

```json
{
  "contractVersion": "1.0",
  "items": [
    { "itemKey": "SP-01", "request": { "contractVersion": "1.0", "testItemId": "PFO_008", "standardIds": ["ISO-12945-1"], "buyerId": "SFL_NGB_10001", "inputs": { "...": "..." } } },
    { "itemKey": "SP-02", "request": { "...": "..." } }
  ]
}
```

- 每项必须携带自己的 `request` 和完整 `inputs`，不共享；
- 最多 100 项；
- 响应 `data.summary`（total/succeeded/failed/requiresManualReview）和 `data.items[]`；逐项检查 `item.success`，失败项展示 `item.error`，不要因单项失败丢弃整批。

### 7.12 运行历史页 `RunHistoryPage`

#### 列表

```http
GET /api/odm-nx/runs?testItemId=PFO_008&outcome=Completed&validationStatus=NeedsManualReview&requiresManualReview=true&limit=20&offset=0
```

- 筛选控件：
  - `testItemId`（下拉）、`buyerId`（输入/下拉）、`externalReference`（输入）
  - `outcome`（`Completed / ForcedCompleted / PartiallyNotApplicable / NotApplicable`）
  - `validationStatus`（`Valid / NeedsManualReview / Invalid`）
  - `requiresManualReview`（是/否）
  - 时间范围 `fromEvaluatedAtUtc` / `toEvaluatedAtUtc`
  - 分页：`limit`（默认 50）+ `offset`；根据 `totalCount` 做分页器
- 表格列：`runId`、`testItemId`、`buyerId`、`outcome`、`validationStatus`、`requiresManualReview`、`externalReference`、`traceTruncated`、`evaluatedAtUtc`。

#### 详情抽屉

- 基本信息：`GET /runs/{runId}` → `Result<OdmNxRunRecordView>`；
- 完整结果：`GET /runs/{runId}/result` → **Exchange 成功信封**，用 `unwrapExchange` 得到 `data`，复用 `EvaluationResultPanel` 展示；
- 如果页面需要保留原始结果文本（给影子对比用），建议直接 `JSON.stringify(res.data)` 保存。

#### 确定性回放

```http
POST /api/odm-nx/runs/{runId}/replay
```

返回 `Result<OdmNxReplayView>`：

```json
{
  "runId": "...",
  "isMatch": true,
  "traceTruncated": false,
  "differences": [],
  "replayedExchangeJson": "{...}"
}
```

- `isMatch = true` 显示绿色“回放一致”；
- `isMatch = false` 用表格展示 `differences[]`：`category / path / storedValue / replayedValue / message`；
- `replayedExchangeJson` 是可解析字符串，可展开显示重放结果。

#### 当前配置重评估

```http
POST /api/odm-nx/runs/{runId}/reevaluate
```

- 返回新的 Exchange 成功信封（新运行结果，带新的 `runId`）；
- 提示用户“已用当前 Active 配置重新计算并生成新运行记录”；
- 可用新旧 `runId` 在运行历史中对比，或把新结果用于影子对比。

### 7.13 影子对比页 `ShadowComparePage`

用于把旧链路参数快照与新 Host 结果做差异对比（P8-11）。

请求：

```http
POST /api/odm-nx/shadow/compare

{
  "scenarioId": "PILLING-WOVEN",
  "legacyParameters": {
    "PillingCycle": 2000,
    "Mode": "Original-Sample Mode"
  },
  "legacySourceHints": {
    "PillingCycle": "Legacy:BuyerFormula"
  },
  "newResultJson": "{...Exchange 成功响应 JSON 字符串...}",
  "categoryOverrides": {
    "FiberContent": "ExpectedDesignDifference"
  },
  "numericTolerance": 0.0001
}
```

前端实现：

- 可从“运行历史详情”带入 `newResultJson`（保存的原始 Exchange 信封文本）；也可以从本页选择一个已保存运行，先调 `/runs/{id}/result` 拿原始文本；
- `legacyParameters` 用 JSON 编辑器（对象）或按参数列表格录入；支持 nested array/object；
- `legacySourceHints`、`categoryOverrides` 可选，用高级折叠区；
- 响应 `value`：
  - `comparedParameterCount / matchedParameterCount / differenceCount`
  - `hasBlockingDifferences`
  - `differences[]`：`classification / scope / key / legacyValue / newValue / message`
- 视觉建议：
  - `HasBlockingDifferences = false`：绿色“可接受”；
  - 分类标签：
    - `LegacyBug` / `NewBug`：红色
    - `SemanticsToConfirm`：橙色
    - `ExpectedDesignDifference`：蓝色/灰色
  - 对差异行提供“重新分类”下拉，作为下一次请求的 `categoryOverrides`。

### 7.14 引用反查（通用能力）

建议放在各实体详情/删除确认前：

```http
GET /api/odm-nx/config/references?resourceType=Parameter&key=PillingCycle
```

`resourceType` 可选：

- `Parameter`（key=参数名）
- `TestItem`（key=TestItemId）
- `Standard`（key=StandardId）
- `StandardFamily`（key=StandardFamilyId）
- `ProcedureProfile`（key=ProcedureProfileId）
- `Buyer`（key=BuyerId）
- `RuleSetPublication`（key=发布 Id 或 Reference）
- `RuleSetReference`（key=RuleSetRef 文本）

响应 `value.usages[]`：

```json
{ "sourceType": "TestItem", "sourceKey": "PFO_008", "field": "RequirementGroups.Base.PillingCycle", "detail": "MissingPolicy=RequireInput" }
```

UI 用途：

- 停用/废弃/删除/归档前弹窗展示“被以下配置引用”；
- 引用为空才允许无提示删除；有引用时给出跳转入口或要求用户确认。

### 7.15 配置导出（可选管理页）

- `GET /api/odm-nx/config/export` → `Result<{ exportJson, exportedAtUtc }>`；
- 前端可将 `exportJson` 直接下载为 `odm-nx-export-{timestamp}.json`，或格式化展示；
- 导出包含主数据、绑定、策略、规则发布快照与源文档，不包含运行记录。

### 7.16 迁移工具（可选管理页）

- `POST /api/odm-nx/migration/dry-run`：只返回报告，不写库；
- `POST /api/odm-nx/migration/apply`：写入 Host 新库；
- 响应是直接 `LegacyMigrationReport`（注意不是 `Result`）：

```json
{
  "success": true,
  "dryRun": true,
  "canApply": true,
  "plannedCount": 7,
  "appliedCount": 0,
  "skippedCount": 0,
  "warningCount": 0,
  "errorCount": 0,
  "items": [{ "entityType": "ParamDefinition", "key": "PillingCycle", "status": "Planned", "message": null }],
  "issues": []
}
```

展示 `items[]` 与 `issues[]`；`canApply = false` 时禁用 apply 按钮。迁移仅包含主数据，不迁移旧规则/公式。

---

## 8. 通用组件建议

### 8.1 `ConditionEditor.vue`

Props：`modelValue`（Condition JSON）、`format`（默认 Dsl）；Emits：`update:modelValue`、`compiled`。

内部：

- DSL 文本框（等宽字体）；
- 编译按钮 → `/odm-nx/config/conditions/compile`；
- 诊断列表（行/列/消息）；
- 可读描述、规范 JSON 折叠展示；
- 外部传入初始条件 JSON 时，如果只有 JSON，可展示只读 JSON 并允许切换 DSL 重新编译（当前后端没有 Condition AST → DSL 反向转换，需重新输入 DSL）。

### 8.2 `DiagnosticsList.vue`

Props：`items`（规则诊断/契约诊断）；显示 `code / severity / message`，有 `line/column` 时显示位置，支持点击 emit `jump(line, column)`。

### 8.3 `RulePreviewPanel.vue`

展示 `isValid`、`diagnostics`、`descriptions`、`parameters`、`ruleTraces`。点击 Preview 只调用预览接口，不自动创建草稿。

### 8.4 `EvaluationResultPanel.vue`

复用单次求值、运行详情、重评估结果。分区：

1. 摘要（outcome / validationStatus / requiresManualReview / runId）
2. Parameters（含 N/A 标记）
3. Validation（需求验收 + 参数校验 + 冲突）
4. Resolutions / Layer Executions / Plan
5. Applicability Decisions
6. Diagnostics
7. 原始 JSON 折叠

### 8.5 `StatusTag.vue`

按状态颜色统一映射：

- Draft：info
- Active / Published：success（Published 可用 primary）
- Deprecated / Archived：warning/info
- Superseded / Pending：warning
- `NeedsManualReview`：warning
- `Invalid` / 失败：danger

---

## 9. Pinia 缓存与联动

建议 store：

### `catalogStore`

- `paramCandidates`、`testItemCandidates`、`standardCandidates`、`standardFamilyCandidates`、`buyerCandidates`、`procedureProfileCandidates`、`ruleSetCandidates`
- 带简单时间戳/手动失效：任何主数据创建、状态变更、规则发布/激活后调用 `invalidateCandidates()`；
- 候选列表接口都返回 Active / Published / Active 数据，不需要前端再次过滤状态。

### `evaluationStore`

- `draftRequest`：当前求值表单；
- `lastExchangeEnvelopeText`：最近一次 Exchange 原始响应文本（用于影子对比）；
- `lastResult`、`lastRunId`；
- `lastInputContract`。

### `ruleWorkbenchStore`

- `currentPublication`、`currentSource`、`previewResult`、`diagnostics`；
- 切换作用域时清空当前草稿状态。

---

## 10. 联调走查脚本（验收顺序）

### 走查 A：Demo Seed → 求值 → 历史/回放

1. `POST /api/odm-nx/demo/seed` → `success = true`；
2. 用 `suggestedExchangeRequestJson` 直接 `POST /api/odm-nx/evaluation/run`；
3. 期望：
   - `success = true`
   - `data.parameters.PillingCycle = 2000`（Woven + Polyester 100%）
   - `data.validation.status = Valid` 或符合配置
   - 返回 `runId`
4. `GET /api/odm-nx/runs` 能找到该 `runId`；
5. `GET /api/odm-nx/runs/{runId}/result` 能返回完整结果；
6. `POST /api/odm-nx/runs/{runId}/replay` → `isMatch = true`；
7. `POST /api/odm-nx/runs/{runId}/reevaluate` → 返回新的运行结果和新的 `runId`。

### 走查 B：从零配置一条规则并跑通

1. 新建/启用参数：`PillingCycle`（Number，`revs`）、`Mode`（String）、`BuyerCode`（String）、`FiberContent`（List）；
2. 新建 TestItem `PFO_008`，添加需求组 `Base`，添加需求 `PillingCycle`（RequireInput）和 `Mode`（UseDefault，默认 `Original-Sample Mode`）；
3. 新建 StandardFamily `ISO-12945`、Standard `ISO-12945-1`，设置贡献 `PillingCycle`；
4. 规则工作台创建 DSL 草稿（`ScopeType=StandardFamily`、`ScopeKey=ISO-12945`、`Version=1.0.0`）→ Preview 通过 → 创建草稿 → Publish → Activate；
5. 新建 Buyer `SFL_NGB_10001`，添加套餐 `PKG-WOVEN` 和套餐行 `L-W`（`testItemId=PFO_008`、`ruleSetRef=StandardFamily:ISO-12945@1.0.0`）；
6. 在求值页调用 input-contract 查看需要补的输入，提交 run；
7. 检查参数、需求验收、来源、Trace 与 N/A 展示。

### 走查 C：条件编译 + 适用性 N/A

1. 条件编辑器输入 DSL 条件 → 编译得到 `conditionJson` 与 `description`；
2. 创建 ApplicabilityPolicy（`targetType = Parameter`、`targetKey = PillingCycle`、`outcome = NotApplicable`、`conditionJson = ...`）；
3. 启用策略（`status = Active`）；
4. 用满足条件的输入执行 run，期望 `parameters.PillingCycle = "N/A"`，`validation.items` 中出现 `NotApplicable`，`applicabilityDecisions` 能看到原因码与作用域；
5. 配置无效时检查 diagnostics 与条件描述，不要在前端自行拼 AST。

### 走查 D：运行历史 → 影子对比

1. 在运行历史详情拿到 Exchange 成功响应JSON（原始文本）；
2. 打开影子对比页，填入旧 ParamSet 快照与 `newResultJson`；
3. 对比报告应显示比较数量、差异列表与分类；
4. 对预期差异（例如 `"N/A"`）应识别为 `ExpectedDesignDifference`；
5. 分类不准确时用 `categoryOverrides` 重新提交，页面展示新的分类结果。

---

## 11. 已知限制与注意事项

1. **逻辑失败也是 HTTP 200**：配置接口失败时 http 状态可能仍是 200，必须用 `unwrapResult` 判断 `isSuccess`；Exchange 接口用 `unwrapExchange` 判断 `success`。
2. **更新接口是整体更新**：例如更新测试项、标准、规则源等需要提交完整字段，不是 PATCH。
3. **删除/状态变更前先引用反查**：特别是参数、标准、标准族、ProcedureProfile、Buyer、发布快照；避免停用/归档后运行期出现 `HOST_MISSING_PRODUCER` 或 `HOST_NOT_FOUND`。
4. **缺少专门更新接口的资源**：需求组激活条件（目前创建时设置，修改需删除重建）、买家套餐/套餐行/ManualPolicy（目前提供新增/删除，不提供单独更新），前端需要据此设计交互。
5. **规则发布状态机**：`Draft → Published → Active → Archived`；发布后不可修改源，只能新建版本；Active 是运行期实际使用的版本；同作用域同版本不能重复创建。
6. **`ruleSetRef` / publication id 区分**：规则发布列表/候选返回的是 `id`（Guid）与 `reference`（字符串）；RequirementPolicy 用 `ruleSetPublicationId`（Guid）；套餐行/Binding/Standard/ManualPolicy 用 `ruleSetRef`（字符串 Reference）。不要混用。
7. **参数字段与类型**：规则动作目标参数必须存在且 Active；数值参数在 `inputs` 里传数字或可转数字的值，避免传空字符串；`FiberContent` 这类 List 参数按数组对象传。
8. **时间统一 UTC**：请求/响应时间为 UTC ISO 字符串，提交日期建议用 `.toISOString()`；显示时转本地时区。
9. **`newResultJson` 必须是字符串**：影子对比接口要求把它作为 JSON 字符串放入请求体，不是嵌套对象。
10. **不要提供 `LegacyImported`**：规则格式选择只展示 `Dsl / StructuredDtoJson / CanonicalJson`。
11. **不要在前端做旧规则迁移**：旧 `Formula / ParamRule / ConditionPattern` 不转换；旧配置页面保持原样。
12. **前端不做权限伪造**：适用性强制覆盖需要授权凭证；当前后端通过 `IApplicabilityOverrideAuthorizer` 校验，前端只负责提交用户输入并展示结果/诊断。

---

## 12. 建议交付里程碑

| 里程碑 | 页面/能力 | 验收 |
|---|---|---|
| M1 基础可用 | Demo、参数、测试项、标准族/标准、买家、候选/分页搜索 | 点击 Seed 后主数据列表可见；能手工创建基础主数据 |
| M2 规则与求值 | 条件编辑器、规则工作台、求值测试页、输入契约 | 能在 UI 完成 DSL 编写→Preview→发布→激活→run |
| M3 运维与验证 | 绑定/策略、运行历史/详情/回放/重评估、引用反查、影子对比 | 能查历史运行、回放一致、对比差异并分类 |
| M4 收尾 | 迁移工具（可选）、通用组件抽离、错误提示/空态/加载态完善 | 走查 A–D 全部通过 |

---

## 13. 后端参考文件

- 旧侧 DTO：`src/Application/Contract/DTOs/OdmNxConfiguration/OdmNxConfigurationContracts.cs`
- 运行 DTO：`src/Application/Contract/DTOs/OdmNxConfiguration/OdmNxRunContracts.cs`
- 影子对比 DTO：`src/Application/Contract/DTOs/OdmNxConfiguration/OdmNxShadowContracts.cs`
- Demo DTO：`src/Application/Contract/DTOs/OdmNxConfiguration/OdmNxDemoContracts.cs`
- 控制器：
  - `src/Web API/OdmNx/OdmNxConfigurationController.cs`
  - `src/Web API/OdmNx/OdmNxPolicyConfigurationController.cs`
  - `src/Web API/OdmNx/OdmNxEvaluationController.cs`
  - `src/Web API/OdmNx/OdmNxRunController.cs`
  - `src/Web API/OdmNx/OdmNxShadowController.cs`
  - `src/Web API/OdmNx/OdmNxInspectionController.cs`
  - `src/Web API/OdmNx/OdmNxDemoController.cs`
  - `src/Web API/OdmNx/OdmNxMigrationController.cs`
- 协议 Schema：
  - `ODM-NX Host/contracts/host-evaluation-exchange.v1.schema.json`
  - `ODM-NX Host/contracts/host-evaluation-batch.v1.schema.json`
  - `ODM-NX Host/contracts/host-evaluation-input-contract.v1.schema.json`

---

## 14. 中英文切换（2026-12-27 实现）

- ODM-NX 页面复用旧架构 `MainLayout.vue` 的语言切换按钮：`useI18n()` 的 `locale` 在 `English` / `Chinese` 之间切换。
- 新增 `src/utils/odmNxI18n.js` 的 `ot(text, ...args)`：
  - `locale === 'English'` 时读取 `src/locales/odmNxEn.js`（中文文案 → 英文）；
  - `locale === 'Chinese'` 时读取 `src/locales/odmNxZh.js`（英文菜单/标签/标题 → 中文）；
  - 支持 `{0}`、`{1}` 占位符，并兼容模板字符串换行符 `\r\n`。
- `ot` 在 Vue 模板渲染期间读取 `i18n.global.locale.value`，切换语言后当前页面会自动重新渲染；`ElMessage` / `ElMessageBox` 等运行时提示按当前语言即时翻译。
- ODM-NX 菜单、顶部标签、页面按钮/表格列名/占位符/校验与确认提示均已接入 `ot()`；无需刷新页面即可全中/全英切换。
- 新增页面文案时：中文源文案直接写中文（模板文本、属性、脚本字符串均可），由 `odmNxEn.js` 提供英文；若源文案本身是纯英文菜单/标题，则在 `odmNxZh.js` 提供中文。


---

## 15. 运行时输入契约前端入口（2026-12-28）

后端已新增 `POST /api/odm-nx/input-contract/runtime`：只传 `testItemId / standardIds / buyerId`（及可选已填 `inputs`）即可自动解析套餐、试算控制层与需求组，并返回待填写的 Condition Context 字段；前端页面需求、请求/响应字段、交互流程见 `docs/32-frontend-change-notice-runtime-input-contract.md`，后端协议说明见 `docs/31-runtime-input-contract.md`。

# DataSheet 状态流转（Approve / Release / Reject / Reopen）—— 前端对接说明

> 面向前端（`NX-lims-Client`）Agent / 开发者。
> 对应后端实现：`DataSheetService`、`CheckListStatusSyncService`、`CheckListController`、`DataEditorController`。
> 关联文档：`LabScheduleMerge-FrontendHandoff.md`、`DataEditor-Calculate-后端对接.md`。

---

## 1. 状态模型

### 1.1 DataSheet 状态（后端领域枚举 `DataSheetStatus`）

| 状态 | 含义 |
|---|---|
| `Created` | 生成完成，尚未进入处理 |
| `InProgress` | 进行中（打开/保存/计算/撤回后） |
| `Completed` | 实验室标记 Done |
| `Approved` | 审核通过 |
| `Released` | 已发布 |
| `Rejected` | 已拒绝（需 reason） |
| `Pending` / `Generating` / `Failed` / `Unknown` | 生成阶段状态 |

### 1.2 ChecklistItem / CheckList 状态（`CheckListStatus`）

前端 `LabSchedule.vue` 使用：`Created` / `InProgress` / `Completed` / `Approved` / `Released` / `Rejected`（与 DataSheet 生命周期同名同值；旧 `Validated` 已在开发环境迁移为 `Approved`）。

### 1.3 DataEditor DTO `status` 映射

`GET /api/DataEditor/get/{checklistId}` 与 `GET /api/DataEditor/get-by-report/{reportNo}` 返回的 `DataSheetResponseDto.status` 仍为三态：

| DataSheetStatus | DTO `status` |
|---|---|
| `InProgress` | `InProgress` |
| `Completed` / `Approved` / `Released` | `Done` |
| 其他（`Created` / `Pending` / `Generating` / `Failed` / `Unknown` / `Rejected`） | `Pending` |

> LabSchedule 列表接口 `/api/LabSchedule/page-result` 中 `dataSheets[].status` 返回 DataSheet 原始枚举名字符串；
> `items[].status` 返回 ChecklistItem 状态枚举名字符串。

---

## 2. 状态流转规则

### 2.1 DataSheet 级

```
Created --(start/save/calculate)--> InProgress --(MarkDone)--> Completed
Completed --(Approve)--> Approved --(Release)--> Released
Completed --(Reopen)--> InProgress
任意状态 --(Reject，reason 必填)--> Rejected
```

约束：

- **Approve**：只允许 `Completed → Approved`，不满足直接失败；
- **Release**：只允许 `Approved → Released`，不满足直接失败；
- **Reject**：**任意状态**都可以 Reject，必须提供非空 `reason`；
- **Done / MarkDone**：只允许 `InProgress → Completed`；
- **Reopen**：只允许 `Completed → InProgress`；`Approved / Released` 拒绝；
- 状态变更操作成功后 `EditorVersion += 1`、`UpdateTime` 严格递增；
- `Completed / Approved / Released` 后 OnlyOffice 保存回调会被后端忽略，不会改回 `InProgress`。

### 2.2 联级同步规则（DataSheet → ChecklistItem → CheckList）

Approve / Release / Reject / MarkDone / Reopen 之后，后端会**同步**重算父级状态（请求返回时已生效，不需要等定时任务）。

ChecklistItem 状态仅当该 `TestItemId` 下**全部 DataSheet** 达到统一口径才变更：

| 该 TestItem 下所有 DataSheet 状态 | ChecklistItem 状态 |
|---|---|
| 全部 `Rejected` | `Rejected` |
| 全部 `Released` | `Released` |
| 全部 `Approved` / `Released` | `Approved` |
| 全部 `Completed` / `Approved` / `Released` | `Completed` |
| 其他混合态（含部分 Rejected / 部分未完成等） | `InProgress`（回退） |

CheckList 状态再按全部 ChecklistItem 状态重算：

| 所有 ChecklistItem 状态 | CheckList 状态 |
|---|---|
| 全部 `Rejected` | `Rejected` |
| 全部 `Released` | `Released` |
| 全部 `Approved` / `Released` | `Approved` |
| 全部 `Completed` / `Approved` / `Released` | `Completed` |
| 其他混合态 | `InProgress` |

联级示例：

- 某 item 有 2 份 DataSheet，均为 `Completed` → item 为 `Completed`；
- Approve 该 item → 2 份都变为 `Approved` → item 变为 `Approved`；
- Release 该 item → 2 份都变为 `Released` → item 变为 `Released`；
- Reject 该 item → 2 份都变为 `Rejected` → item 变为 `Rejected`；
- 若某 item 的 DataSheet 一份 `Completed`、一份 `Rejected` → item 回退 `InProgress`。

---

## 3. 新增接口契约（LabSchedule 单条操作）

统一路由前缀：`{API_BASE}/checklist`（`api/CheckList`，大小写不敏感）。

### 3.1 Approve

- **Method / Path**：`POST /api/CheckList/approve`
- **请求体**：

```json
{
  "checklistId": "guid",
  "checkListItemId": "guid",
  "datasheetId": "guid"
}
```

- **后端行为**：
  1. 找到 `checklistId` 下的 `checkListItemId`；
  2. 找出该 item 下（按 `CheckListId + TestItemId`）的**全部 DataSheet**；
  3. 任意一份不是 `Completed` → 返回失败，不做任何修改；
  4. 全部变为 `Approved`，并同步联级 ChecklistItem / CheckList。
- **成功响应**：

```json
{ "isSuccess": true, "error": null, "errorCode": null, "errorDetails": null }
```

- **典型失败 `error`**：
  - `只有已完成的数据单才能批准`
  - `ChecklistItem 不存在`
  - `该检测项下没有 DataSheet`
  - `批准失败: ...`

### 3.2 Release

- **Method / Path**：`POST /api/CheckList/release`
- **请求体**：同上
- **后端行为**：
  1. 该 item 下任意一份 DataSheet 不是 `Approved` → 返回失败；
  2. 全部变为 `Released`，并同步联级。
- **典型失败 `error`**：
  - `只有已批准的数据单才能发布`
  - `发布失败: ...`

### 3.3 Reject

- **Method / Path**：`POST /api/CheckList/reject`
- **请求体**：

```json
{
  "checklistId": "guid",
  "checkListItemId": "guid",
  "datasheetId": "guid",
  "reason": "拒绝原因"
}
```

- **后端行为**：
  1. `reason` 去除首尾空白后为空 → 返回失败；
  2. **任意状态**的 DataSheet 都允许拒绝；
  3. 该 item 下全部 DataSheet 置为 `Rejected`，`reason` 暂存到 `DataSheet.ErrorMessage`；
  4. 同步联级 ChecklistItem / CheckList。
- **典型失败 `error`**：
  - `拒绝原因不能为空`
  - `拒绝失败: ...`

### 3.4 通用注意事项

- `datasheetId` 可选；后端按 `checklistId + checkListItemId` 定位该 item 下全部 DataSheet 统一操作，**不是只操作首份**；
- 响应判断请兼容 `isSuccess`（当前 `Result` 契约）与旧字段 `success`，错误信息优先取 `error`（其次 `message`）；
- 成功后会立即调用 `search()` 刷新列表，此时 item / checklist 状态已同步更新。

---

## 4. 前端交互建议

1. **按钮可用状态**（后端仍会兜底校验）：
   - Approve：该 item 下所有 `dataSheets[].status === 'Completed'` 时可用；
   - Release：该 item 下所有 `dataSheets[].status === 'Approved'` 时可用；
   - Reject：任意状态可用，点击必须弹出输入框且非空。
2. **Reject 二次输入**：当前 `handleReject` 已用 `ElMessageBox.prompt` 采集 reason 并放在 `{ reason }`，保持现有行为即可。
3. **响应处理**：`doItemAction` 已兼容 `res.data.isSuccess ?? res.data.success`，并优先展示 `res.data.error`。
4. **`Approve All` / `Release All` 尚未接后端**：当前仍走前端 `mockRequest`；如后续需要，请告知后端补批量接口后再切换。
5. **Approver / userId**：前端提交的 `userId`、item 上的 `approver` 后端暂未持久化；`DataSheet.ErrorMessage` 暂存 reject reason，列表接口暂未返回该字段。

---

## 5. DataEditor 既有接口状态配合（摘要）

- `GET /api/DataEditor/get/{checklistId}` / `GET /api/DataEditor/get-by-report/{reportNo}`：状态按 §1.3 映射；
- `POST /api/DataEditor/start/{checkListId}`：只把 `Created` 批量改为 `InProgress`（幂等、不改版本/时间），返回最新列表；
- `POST /api/DataEditor/mark-done/{datasheetId}`：只允许 `InProgress → Completed`；
- `POST /api/DataEditor/reopen/{datasheetId}`：只允许 `Completed → InProgress`，`Approved / Released` 返回 `已审核/已发布的数据单不能撤回`；
- `POST /api/DataEditor/calculate`：`Completed` 返回 `该数据单已完成，不能重新计算`，`Approved / Released` 拒绝；成功状态不变、`EditorVersion + 1`；
- `POST /api/DataEditor/onlyoffice/callback`：`Completed / Approved / Released` 状态忽略保存，不覆盖文件、不回退状态。

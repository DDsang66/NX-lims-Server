# Application/Contract/DTOs/LabScheduleContext — 实验排程契约

> 本文件是该目录的**协作入口文档**。接手前先读完，即可掌握本目录有哪些 DTO、字段语义、以及哪些字段会影响下游行为。
>
> 最后更新：基于 `9ca5e4d`。

---

## 1. 一句话定位

**实验排程（LabSchedule）相关的入参/出参契约。** 只放数据形状，不含逻辑。

## 2. 目录内容

| DTO | 用途 |
|---|---|
| `MergeLabScheduleDto` | 「合并选中的 DataSheet」接口的请求体 |
| `MergeDataSheetItemDto` | `MergeLabScheduleDto` 的数组元素，描述单个待合并文档及其「是否继承前一节」的取舍 |

## 3. `MergeLabScheduleDto`

请求体，对应合并接口（处理方：`LabScheduleUseCaseService.HandleDataSheetMerge`）。

| 字段 | 类型 | 说明 |
|---|---|---|
| `ChecklistId` | `Guid` | 测试清单 ID |
| `ReportNumber` | `string` | 测试单号；同时用作输出目录名与文件名前缀 |
| `TestGroup` | `string` | 测试组；参与输出文件名 |
| `SelectedDataSheets` | `MergeDataSheetItemDto[]` | **选中的待合并文档列表**（原 `SelectedDataSheetUrls: string[]` 已被替换） |

## 4. `MergeDataSheetItemDto`

| 字段 | 类型 | 说明 |
|---|---|---|
| `Url` | `string` | DataSheet 的相对 WebRoot 路径，沿用前端原有传法 |
| `InheritPreviousSection` | `bool?` | 本文档是否**继承前一节**（页眉页脚 + 不分页），三态（见下） |

### `InheritPreviousSection` 的三态语义

| 值 | 含义 |
|---|---|
| `null`（默认，前端不传） | 跟随 `DocxMergeOptions.InheritPreviousSection`（当前默认 `false` = 不继承） |
| `false` | **不继承**：复制本文档自己的页眉页脚，并**强制另起一页** |
| `true` | **继承前一节**：不写页眉页脚引用（沿用前一节），`Continuous` 分节符同页继续，两节之间自动插入一个空行 |

> ⚠️ 一个开关同时管两件事：**页眉页脚继承 + 是否分页**。
> 无法表达「继承页眉但另起一页」或「独立页眉但同页继续」——这是刻意的简化，若将来需要再拆成两个字段。
>
> 另：`PageSize` / `PageMargin` **不受本开关影响**，始终克隆源文档自身的设置。

### 契约如何流向合并层

```
MergeLabScheduleDto.SelectedDataSheets
  → HandleDataSheetMerge 映射
  → DocxMergeSection { FilePath = WebRoot + Url, InheritPreviousSection = InheritPreviousSection }
  → SectionMerger.Append：
        inherit = section.InheritPreviousSection ?? options.InheritPreviousSection
        inherit ? Continuous + 不写 headerReference + 插空行
                : 按 options.DefaultSectionBreak 分节 + 复制 headerReference
```

合并层只按值执行，不做业务判断；「哪些文档要继承、哪些不要」完全由上层决定。

> **封面/目录填充**：合并完成后由 `IDataSheetCoverIndexFiller` 原地填写 `DataSheet_Cover.docx` 抛出的合并文件——封面 `ReportNumber` 取请求 `ReportNumber`，`Date` 取合并当天 `yyyy-MM-dd`；第二页 Index 目录按 `SelectedDataSheets` 顺序写入「序号 | 子文档首个标题」。

> **附带效果**：继承模式下还会额外删除该份文档正文第一个表格的前 3 行（`DocxMergeOptions.TrimLeadingTableRows = 3`），用于去掉与前一节重复的报告号表头。该行为由调用点固定配置，**前端无需传参**。无表格或行数不足时只记 WARN 日志、不阻断合并。

### 业务默认值写在调用点

`HandleDataSheetMerge` 显式传 `new DocxMergeOptions { InheritPreviousSection = false }`，**没有改基础层默认值**。理由：基础层不预设业务默认，避免波及未来所有调用方。

## 5. 关联文档

| 文档 | 内容 |
|---|---|
| `doc\guides\LabScheduleMerge-FrontendHandoff.md` | **可直接转发给前端的对接说明**（报文对比、语义反转警告、联调自查） |
| `src\Infrastructure\Service\DocxMerger\AGENTS.md` | 合并器实现、per-section 继承控制的决策链、已知限制 |

## 6. 已知风险

| # | 风险 | 说明 |
|---|---|---|
| 1 | `Url` 前导斜杠 | `Path.Combine(WebRoot, url)` 遇 rooted 路径会丢弃 WebRoot → `FileNotFoundException`。项目其他位置（`WordTemplateValidator`）是显式 `TrimStart('/','\\')` 的，此处未做 |
| 2 | 路径穿越 | `Url` 与 `ReportNumber` 均来自请求体且无净化，理论上可拼到 WebRoot 之外。项目在 `TemplateName`/`BusinessCategory` 上有 `SanitizeSegment`，此处无对应保护 |
| 3 | 旧字段被静默忽略 | 前端若仍传 `copyHeaderFooter`，不会报错、会被忽略走默认——排查时容易误判为后端不生效 |

> 三条均为已知问题，本次未修，登记待办。

## 7. 修改日志

| 基线 | 变更 |
|---|---|
| `9ca5e4d` | 新建本文档。`MergeLabScheduleDto.SelectedDataSheetUrls`（`string[]`）替换为 `SelectedDataSheets`（`MergeDataSheetItemDto[]`）；新增 `MergeDataSheetItemDto`。 |
| `9ca5e4d` | **字段改名 + 语义合并**：`MergeDataSheetItemDto.CopyHeaderFooter`（`bool?`，语义"是否复制自己的页眉页脚"）→ `InheritPreviousSection`（`bool?`，语义"是否继承前一节：页眉页脚 + 不分页"）。同步 `DocxMergeSection` / `DocxMergeOptions`。默认值反转为「不继承 + 另起一页」，且由调用点显式声明而非改基础层默认。**旧字段名彻底移除，前端必须同步上线。** |
| `9ca5e4d` | 调用点新增 `TrimLeadingTableRows = 3`：继承模式下去掉本份文档第一个表格的前 3 行（去重报告号表头）。该值由后端固定配置，DTO 不新增字段。 |

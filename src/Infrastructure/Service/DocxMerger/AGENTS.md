# Infrastructure/Service/DocxMerger — docx 合并

> 本文件是该目录的**协作入口文档**。接手前请先读完，即可掌握：合并器能做什么、4 个类各自职责、per-section 继承控制（页眉页脚 + 分页）、已知边界在哪。
>
> 最后更新：基于 `9ca5e4d`。

---

## 1. 一句话定位

**把多个单节 docx 依次追加到一份底稿后面，每个子文档独立成一节。**

底层实现是 OpenXML **克隆 `Body` 子元素 + 重建 `sectPr`**，**不是 `AltChunk`**（不依赖 Word 二次解析，可控性更高）。

| 项 | 内容 |
|---|---|
| 接口 | `IDocxMergeService : ISingletonDependency`（`src\Infrastructure\Interface\IDocxMergeService.cs`） |
| 实现 | `DocxMergeService : IDocxMergeService, ISingletonDependency` |
| 契约 DTO | `DocxMergeSection`、`DocxMergeOptions`（都在 `src\Domain\Contract\Util\`，**不在本目录**） |
| 层归属 | Infrastructure 技术实现，不含业务语义 |

## 2. 目录内容总览

| 文件 | 职责 |
|---|---|
| `DocxMergeService.cs` | 唯一对外入口：校验 → 复制底稿 → 逐节追加 → 保存 → 可选 XML dump |
| `SectionMerger.cs` | 核心：把单个子文档作为新一节追加进目标文档（下沉旧 `sectPr` → 克隆内容 → 追加新 `sectPr`） |
| `RelationshipCopier.cs` | 页眉/页脚 Part 深拷贝、Part 关系递归复制、关系 ID 重写、断链清理 |
| `DocxXmlDumper.cs` | XML 诊断导出，受 `DocxMergeOptions.DumpXmlForDiagnostics` 开关控制，**不在主路径** |
| `DataSheetCoverIndexFiller.cs` | 合并完成后填写封面 ReportNumber/Date（yyyy-MM-dd），并按合并子文档标题动态生成第二页 Index 目录（序号 + docx 标题，超出模板预留行自动克隆） |

## 3. 入口契约

### `DocxMergeService.MergeAsync`

```csharp
Task MergeAsync(
    string baseDocxPath,                    // 底稿路径，必须存在
    IEnumerable<DocxMergeSection> sections, // 子文档列表
    string outputPath,                      // 输出路径（父目录会自动创建）
    DocxMergeOptions? options = null,       // null 时用构造函数注入的默认值
    CancellationToken ct = default)
```

| 行为 | 说明 |
|---|---|
| 底稿保护 | 先 `File.Copy(底稿 → 输出)`，再打开**输出**改写。**底稿永不修改** |
| 参数校验 | 底稿/输出路径非空、底稿存在、每个子文档 `FilePath` 非空且存在，缺一即抛 |
| 取消 | `ct` 只在每次循环前检查，**不作用于 IO 调用**（当前实现是同步 IO + 末尾 `await Task.CompletedTask`） |
| 诊断 | `options.DumpXmlForDiagnostics == true` 时把合并结果的 XML 导出到 `options.DumpDirectory` |

### `DocxMergeOptions`（全局选项）

| 属性 | 默认 | 作用 |
|---|---|---|
| `OverwriteOutput` | `true` | 是否覆盖已存在的输出文件 |
| `InheritPreviousSection` | `false` | **全局**是否继承前一节（页眉页脚 + 不分页）。详见 §4 |
| `TrimLeadingTableRows` | `0` | 继承模式下去掉子文档第一个表格的前 N 行（去重报告号表头）；非继承模式忽略 |
| `DefaultSectionBreak` | `NextPage` | 新节的分节符类型（`NextPage` / `Continuous` / `EvenPage` / `OddPage`） |
| `DumpXmlForDiagnostics` | `false` | 是否输出调试 XML |
| `DumpDirectory` | `null` | 调试 XML 目录，为空则写 Console |

## 4. ★ per-section 继承控制（页眉页脚 + 分页）

### 契约

`DocxMergeSection.InheritPreviousSection`（`bool?`，三态）：

| 值 | 含义 |
|---|---|
| `null`（默认） | **跟随** `DocxMergeOptions.InheritPreviousSection` 的全局设置 |
| `false` | **不继承**：复制本文档自己的页眉页脚，**强制另起一页** |
| `true` | **继承前一节**：不写页眉页脚引用（沿用前一节），`Continuous` 同页继续，两节间自动插一个空行 |

**一个开关同时管两件事**（页眉页脚继承 + 是否分页），无法表达「继承页眉但另起一页」或「独立页眉但同页继续」——这是刻意的简化。

### 决策链

```mermaid
flowchart TD
    A["inherit = section.InheritPreviousSection ?? options.InheritPreviousSection"] --> B{"inherit ?"}
    B -->|"true"| C["SectionType = Continuous（覆盖源文档 nextPage）"]
    B -->|"false"| D["SectionType = MapSectionMark(options.DefaultSectionBreak)"]
    C --> E["不写 headerReference → 继承前节页眉页脚"]
    E --> F["追加内容前插入一个空段落做分隔"]
    D --> G["复制源文档 headerReference"]
    E --> H["PageSize / PageMargin 始终克隆源文档"]
    G --> H
```

### 生效位置

```csharp
// SectionMerger.Append
var inheritPreviousSection = section.InheritPreviousSection ?? options.InheritPreviousSection;

// 继承时先插入空段落（在 MoveTrailingSectionPropertiesIntoLastParagraph 之后）
if (inheritPreviousSection) targetBody.AppendChild(new Paragraph());

// 分节符：继承 → Continuous；否则按全局（不再克隆源文档 SectionType）
var newSectPr = BuildSectionProperties(sourceSectPr, options, inheritPreviousSection);

// 页眉页脚：继承模式不写 headerReference
if (!inheritPreviousSection) RelationshipCopier.CopyHeaderFooterReferences(...);
```

### 为什么非继承模式不再克隆源文档的 `SectionType`

旧实现优先克隆源文档的 `SectionType`，而 Word 保存的 docx 通常显式带 `<w:type w:val="nextPage"/>`，导致 `DefaultSectionBreak` 形同虚设（配了也不生效）。现改为两个分支都完全确定，不依赖源文档的偶然状态。

### 职责边界

- **上层调用方**决定「哪些文档要继承」，通过 `DocxMergeSection.InheritPreviousSection` 传入；
- **合并层**只按值执行，不读配置、不做业务判断。

### 默认值写在哪里

`DocxMergeOptions.InheritPreviousSection` 基础层默认 `false`（保守），业务默认由调用方显式声明——当前唯一调用方 `LabScheduleUseCaseService` 传 `new DocxMergeOptions { InheritPreviousSection = false }`，不依赖基础层预设。

### 空行插入为什么放在新节起始

`Continuous` 分节符下两节内容紧贴，需要一个空段落做视觉分隔。空段落 `AppendChild` 到目标 `Body`（此时旧节的 `sectPr` 已被下沉到上一个段落），因此它属于**新节的起始**，不会影响前一节的排版。

### 继承模式下裁剪报告号表头

子文档自带的报告号表头在「继承前一节」时与上一份重复，因此继承模式下会删除**正文第一个表格的前 N 行**（N = `DocxMergeOptions.TrimLeadingTableRows`）。

| 项 | 规定 |
|---|---|
| 生效条件 | **仅** `InheritPreviousSection == true` 且 `TrimLeadingTableRows > 0`；非继承模式完全忽略 |
| 作用对象 | 源文档 `Body` 的**直接子元素**里第一个 `Table`（不用 `Descendants`，避免误伤单元格内嵌套表格） |
| 修改时机 | 克隆内容**之前**（在 §4 的空行插入之后、`ComputeLastValidIndex` 之前）；改的是内存 DOM，源文档只读打开且不 `Save`，磁盘文件不受影响 |
| 无表格 | WARN 日志，跳过，不阻断合并 |
| 行数不足 | WARN 日志，删除实际存在的行（有多少删多少） |

> 局限：本项与继承模式**捆绑**，无法表达「不继承页眉但也要去报告号表头」。如将来有需要，再拆成独立开关。

## 5. 已知限制（登记，未修）

| # | 限制 | 影响 |
|---|---|---|
| 1 | **正文里的图片/超链接不会随合并迁移** —— `RelationshipCopier` 只对页眉/页脚 Part 调用关系复制，**未对 `targetMain` 调用** | 子文档正文含图片时，合并后图片丢失且**不报错**（静默失败） |
| 2 | **假设所有子文档与底稿共享同一套样式** —— 未做 `styles.xml` 合并或冲突消解 | 子文档用了底稿没有的样式时，格式回退到默认（静默） |
| 3 | `MergeAsync` 是**假异步** —— 全程同步 IO，末尾 `await Task.CompletedTask` | 调用方在请求线程上 `await` 等同同步执行；`ct` 无法中断进行中的 IO |
| 4 | `targetDoc.MainDocumentPart!` 使用 null-forgiving | 异常输入下会是 NRE 而非可读异常 |

> 当前唯一调用方（DataSheet 汇总，正文以文本表格为主）不触发限制 1/2。**若要把含图表的报告纳入合并，限制 1 必须先补**：在 `SectionMerger` 中对 `targetMain` 补一次关系复制（`RelationshipCopier.cs` 那套逻辑可直接复用）。

## 6. 上层调用方

| 调用方 | 场景 |
|---|---|
| `LabScheduleUseCaseService`（Application 层） | 把多个 DataSheet 文档合并成一份汇总文档；合并完成后调用 `IDataSheetCoverIndexFiller.Fill` 填写 `DataSheet_Cover.docx` 封面单号/日期并生成第二页 Index 目录 |

调用面很窄，改动本目录的影响半径小。

## 7. 修改日志

| 基线 | 变更 |
|---|---|
| `9ca5e4d` | 新建本文档。同次改动：`DocxMergeSection` 新增 `bool? CopyHeaderFooter`（三态，`null` = 跟随全局）；`SectionMerger.Append` 签名由 `string sourcePath` 改为 `DocxMergeSection section`，页眉页脚判断改为 `section.CopyHeaderFooter ?? options.CopyHeaderFooter`；`DocxMergeService` 调用点相应传 `section`。目的：支持「按单个子文档」控制页眉页脚，具体取舍由上层调用方通过签名决定。 |
| `9ca5e4d` | **改名 + 语义合并**：`CopyHeaderFooter`（"是否复制自己的页眉页脚"）→ `InheritPreviousSection`（"是否继承前一节：页眉页脚 + 不分页"），三个类同步（`DocxMergeOptions` / `DocxMergeSection` / `MergeDataSheetItemDto`），全局默认由 `true` 反转为 `false`。`BuildSectionProperties` 重写：**不再克隆源文档的 `SectionType`**（旧实现下 `DefaultSectionBreak` 被 Word 默认的 `nextPage` 压掉、形同虚设），改为两分支完全确定：继承→`Continuous`，非继承→按 `DefaultSectionBreak`。继承模式额外在追加内容前插入一个空段落做视觉分隔。业务默认值由调用点（`LabScheduleUseCaseService`）显式声明，不改基础层预设。§4 整节重写为「per-section 继承控制」。 |
| `9ca5e4d` | 新增 `DataSheetCoverIndexFiller`（`IDataSheetCoverIndexFiller`）：`LabScheduleUseCaseService.HandleDataSheetMerge` 在合并完成后调用，填写 `DataSheet_Cover.docx` 封面的 `ReportNumber` 与 `Date`（`yyyy-MM-dd`），并从各子文档首个标题提取名称生成 Index 目录（序号 + 标题）；目录行不足时克隆末行，保留模板表头与跨列空白行原样。 |
| `9ca5e4d` | 新增 `DocxMergeOptions.TrimLeadingTableRows`（int，默认 0）与 `SectionMerger.RemoveLeadingTableRows`：继承模式下删除子文档正文第一个表格的前 N 行，用于去掉与前一节重复的报告号表头。仅在 `InheritPreviousSection == true` 且 N > 0 时生效；无表格或行数不足只记 WARN、不阻断合并。调用点（`LabScheduleUseCaseService`）传 `TrimLeadingTableRows = 3`。§3 属性表与 §4 同步更新。 |

## 8. 未来优化方向

1. **正文图片/超链接迁移**（限制 1）：对 `targetMain` 补 `CopyPartRelationships` + rId 重映射。这是把这个合并器用于含图表报告的前置条件。
2. **样式表合并**（限制 2）：`styles.xml` diff + 冲突样式重命名，工作量较大，需先确认业务是否真的需要跨模板合并。
3. **真异步化**（限制 3）：`File.CopyAsync` + `OpenAsync`，或至少在每节之间 `await Task.Yield()`，让 `ct` 真正生效。
4. **页码/目录**：在 `sectPr` 处补 `footerReference` + `PgNumType`，支持跨节连续页码。

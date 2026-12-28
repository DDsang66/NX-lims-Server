# 11 新规则编写/注入器（Rule Authoring）设计与调用链路

> 状态：**已实现（A1 ~ A7，2026-12-24）**。本文定义优先级提前后的新规则编写/注入器（下称 Authoring）的边界、模块位置、调用链路、各链路流转数据与测试用例；不依赖旧 `ConditionPattern`，旧 `Formula/ParamStructure/ParamRule` 仅作为后续可选 legacy 导入来源。

## 0. 已确认决策

1. **优先级提前**：Authoring 组排在 P8-03 之前讨论与实现；其他 Phase 不取消。
2. **独立类库**：新增 `ODM-NX Host/src/OdmNx.Host.Authoring`，作为独立纯类库。
3. **第一版入口三者一起**：规范规则集 JSON、结构化 DTO/Builder、人类友好 DSL。
4. **编译期模板/宏**：承接旧 `Formula` 中值得保留的复用能力，展开后只保留 Core AST，运行时不做宏解释。
5. **可回编辑**：三种来源都要保存可编辑源与格式，草稿可重新打开编辑、重新编译、再次发布。
6. `CheckListItem` 等外层业务挂件不进入 Authoring；旧 `ConditionPattern` 转换不再是主链路前置，后续仅作为可选 legacy 迁移适配。

## 1. 定位与边界

```text
规则编写输入（规范 JSON / 结构化 DTO / 人类友好 DSL / 编译期模板）
        │
        ▼
OdmNx.Host.Authoring（解析 / 宏展开 / 编译 / 校验 / 描述 / 预览）
        │ 输出：Core RuleSetSnapshot + 规范 JSON + 内容哈希 + 诊断
        ▼
OdmNx.Host.Application（Authoring 用例 + RuleSetPublication 生命周期 + 源文档持久化）
        │
        ▼
OdmNx.Host.Infrastructure（RuleSetPublication / RuleSetAuthoringDocument 仓储）
        │
        ▼
ScopedRuleSetProvider → EvaluationPlanResolver → ODM-NX Core ParamEngineRuntime
```

Authoring 的职责：
- 将三种编写形式编译为**唯一规范表示**：Core `RuleSetSnapshot` / `RuleSet JSON`；
- 复用 Core `RuleSetValidator` 做结构校验、Core `ExpressionDescriber` 做可读说明；
- 支持在不落库的情况下 Dry-run 预览（参数、Trace、诊断）；
- 输出确定性的规范 JSON 与内容哈希，供 `RuleSetPublication` 版本化发布。

Authoring 不负责：
- 运行时求值语义（归 Core）；
- 运行期作用域组合与执行顺序（归 Host `EvaluationPlanResolver`/`EvaluationOrchestrator`）；
- `CheckListItem / Order / TestPoint` 等外部业务挂件；
- 旧 `ConditionPattern`/`Formula` 的数据导入：**不实施规则转换**；旧规则留在旧架构，仅 P8-10 主数据导入可选。

## 2. 模块与依赖

```text
OdmNx.Host.Authoring
  ├─ 依赖：ParamEngine.Core（AST / RuleSetValidator / ExpressionDescriber）
  ├─ 依赖：ParamEngine.Application（仅用于预览调用 IParamEngineRuntime）
  └─ 不依赖：Host Domain/Application/Infrastructure、EF、ASP.NET、旧宿主、CheckListItem

OdmNx.Host.Application
  └─ 引用 OdmNx.Host.Authoring；负责编译结果 → RuleSetPublication + 源文档的用例编排

OdmNx.Host.Infrastructure
  └─ 持久化 RuleSetPublication（已有）与 RuleSetAuthoringDocument（新增）

OdmNx.Host.Integration
  └─ 后续可选：旧 ConditionPattern / Formula / ParamStructure / ParamRule 导入适配
```

建议目录：

```text
ODM-NX Host/src/OdmNx.Host.Authoring/
├─ Contracts/        # 编写模型、诊断、编译结果、预览结果
├─ Json/             # 规范 JSON 入口
├─ Dto/              # 结构化 DTO / Builder
├─ Dsl/              # Lexer / Parser / Lowering
├─ Templates/        # 编译期模板/宏展开
├─ Validation/       # Core RuleSetValidator 适配 + 语义检查
├─ Preview/          # 内存快照 Dry-run
└─ Formatting/       # 规范 JSON 写出与稳定哈希
```

## 3. 核心数据模型

### 3.1 编写来源

```text
RuleAuthoringFormat: CanonicalJson | StructuredDtoJson | Dsl | LegacyImported
```

```text
RuleAuthoringSource
  Format: RuleAuthoringFormat
  SourceText: string          // 用户可编辑源文本/JSON
  TemplateText?: string       // DSL/JSON 中的模板/宏定义（若与源分离）
  SourceSchemaVersion: string // Authoring 源格式版本（如 "1.0"）
  CompilerVersion: string     // 编译时 Authoring 版本，便于重编译审计
```

### 3.2 编译结果

```text
RuleAuthoringCompilationResult
  IsValid: bool
  Snapshot?: RuleSetSnapshot
  CanonicalJson?: string            // 规范 Core RuleSet JSON
  ContentHash?: string              // SHA-256
  Diagnostics: IReadOnlyList<RuleAuthoringDiagnostic>
  RuleDescriptions?: IReadOnlyList<RuleDescriptionItem> // ExpressionDescriber 输出（可选）
```

```text
RuleAuthoringDiagnostic
  Code: string
  Severity: Error | Warning
  Message: string
  Format: RuleAuthoringFormat
  Line?: int
  Column?: int
  Path?: string   // JSON/AST 路径或 DSL 位置上下文
```

诊断码约定（初始）：
- `AUTHORING_JSON_SYNTAX`
- `AUTHORING_DTO_INVALID`
- `AUTHORING_DSL_SYNTAX`
- `AUTHORING_MACRO_NOT_FOUND` / `AUTHORING_MACRO_EXPANSION_ERROR`
- Core `RuleSetValidator` 的问题码透传（如 `function.unknown` 等，以 Core 实际码为准）
- `AUTHORING_SEMANTIC_WARNING`

### 3.3 预览结果

```text
RuleAuthoringPreviewRequest
  Source: RuleAuthoringSource
  Conditions: IReadOnlyDictionary<string, object?>   // 样例输入条件
  TraceLevel: EvaluationTraceLevel
```

```text
RuleAuthoringPreviewResult
  Compilation: RuleAuthoringCompilationResult
  Parameters: IReadOnlyDictionary<string, object?>
  RuleTraces: IReadOnlyList<RuleMatchTrace>
  Diagnostics: IReadOnlyList<RuleAuthoringDiagnostic>
```

### 3.4 可编辑源文档（新增持久化）

`RuleSetPublication` 继续只保存规范 AST JSON；可编辑源放独立文档，1:1 关联发布草稿：

```text
RuleSetAuthoringDocument
  Id: Guid
  RuleSetPublicationId: Guid（唯一）
  Format: RuleAuthoringFormat
  SourceText: string
  TemplateText?: string
  SourceSchemaVersion: string
  CompilerVersion: string
  CreatedAtUtc / UpdatedAtUtc / CreatedBy / UpdatedBy
```

- 仅草稿可修改源；发布后源保留为溯源记录，不可修改；
- 发布快照只依赖 `RuleSetPublication.RuleSetJson`，运行时不需要源文档；
- 可选建表：`rule_set_authoring_documents`（唯一索引 `rule_set_publication_id`）。

## 4. 调用链路与流转数据

### 4.1 链路 A：规范规则集 JSON → 编译校验 → 发布

```text
调用方
  │ CompileRuleAuthoringCommand { Format=CanonicalJson, SourceText=ruleSetJson }
  ▼
IRuleAuthoringCompiler.Compile
  │ 1. JsonSerializer.Deserialize<RuleSetSnapshot>(SourceText, CoreRuleSetJson.Options)
  │ 2. 序列化规范 JSON（确定性字段顺序/默认值规则）
  │ 3. RuleSetValidator.Default.Validate(snapshot)
  │ 4. 计算 ContentHash = SHA256(CanonicalJson)
  ▼
RuleAuthoringCompilationResult { Snapshot, CanonicalJson, ContentHash, Diagnostics }
  │
  ▼
RuleAuthoringApplicationService.CreateDraftAsync / UpdateDraftAsync
  │ CompileRuleSetPublicationCommand
  ▼
RuleSetPublicationService.CreateAsync / UpdateContentAsync / Publish / Activate
  │ 校验 version/schemaVersion 一致 + RuleSetValidator
  ▼
RuleSetPublication（RuleSetJson = CanonicalJson） + RuleSetAuthoringDocument（Format/SourceText）
  │
  ▼
发布后：ScopedRuleSetProvider.GetAsync(publication.Reference) → RuleSetSnapshot → Core
```

**流转数据**：
- 输入：`SourceText`（规则集 JSON）、`ScopeType`、`ScopeKey`、`Version`、`SchemaVersion`；
- 中间：`RuleSetSnapshot` → `CanonicalJson` → `ContentHash`；
- 持久化：`rule_set_publications.rule_set_json`（规范 JSON）+ `rule_set_authoring_documents`（源文本与格式）；
- 返回：`RuleSetPublicationDto` + `RuleAuthoringCompilationResult`（若需保留描述/诊断）。

### 4.2 链路 B：结构化 DTO / Builder → Core AST

```text
调用方（代码/前端表单）
  │ RuleSetAuthoringModel { Version, SchemaVersion, Rules[] }
  │   ConditionModel / ValueModel / ActionModel（强类型模型）
  ▼
RuleAuthoringStructuredDtoCompiler.Compile
  │ DTO / Builder → Core AST（ConditionNode / ValueExpression / AssignAction）
  │ → RuleSetSnapshot
  ▼
（后续与链路 A 相同）
  │ 序列化规范 JSON → RuleSetValidator → ContentHash → RuleSetPublication + SourceDocument
```

**流转数据**：
- 输入：`RuleSetAuthoringModel` 强类型对象树；
- 编译产物：Core `RuleSetSnapshot`（不保留中间 DTO 类型进入 Core）；
- 持久化源文档：`Format=StructuredDtoJson`，`SourceText` 保存规范化后的模型 JSON（或调用方提交的 DTO JSON），确保再次打开可编辑；
- 支持能力：Core AST 全量节点、值表达式、函数、`switch`、`map/filter`、动作链、`isRequired`/`defaultValue`、规则 `priority/isActive/stopOnMatch`。

### 4.3 链路 C：人类友好 DSL → 解析 → 编译 → 校验/预览/发布

```text
DSL 文本
  │ Lexer → Token（带行列）
  │ Parser → DSL AST（带行列/源区间）
  │ TemplateExpander（若有 template/macro）→ 展开后的 DSL AST
  │ Lowering → Core AST（ConditionNode / ValueExpression / AssignAction）
  │ RuleSetSnapshot { Version, SchemaVersion, Rules }
  ▼
RuleSetValidator + 确定性 JSON 写出 + ContentHash
  │
  ├─ 仅预览：PreviewRunner（内存 provider + Core ParamEngineRuntime）→ Parameters + RuleTraces
  └─ 保存发布：RuleAuthoringApplicationService → RuleSetPublicationService → Publication + SourceDocument
```

**流转数据**：
- 输入：DSL 源文本（含 `ruleset` 头、规则、可选 `template` 定义）；
- 语法诊断：`RuleAuthoringDiagnostic { Code=AUTHORING_DSL_SYNTAX, Line, Column, Message }`；
- 中间：DSL AST → 展开后 DSL AST → Core `RuleSetSnapshot`；
- 源持久化：`Format=Dsl`，保存原始 DSL（及独立 `TemplateText`），可原样回显编辑；
- 最终发布：稳定规范 JSON 与内容哈希，后续仅由 Core AST 驱动运行时。

### 4.4 模板/宏展开链路

```text
DSL/DTO/JSON 源 + TemplateText
  │ TemplateParser（模板名 + 参数/表达式定义）
  ▼
TemplateExpander：在编译期递归展开、检测循环/未定义
  ▼
展开后的 Core AST 规则集
  ▼
RuleSetValidator → CanonicalJson
```

- 模板只在 Authoring 编译期存在；发布快照不包含 `template` 名称或引用；
- 修改模板必须通过草稿更新并把模板定义保存在源文档中，重新编译生成新的内容哈希；
- 模板展开失败产生 `AUTHORING_MACRO_*` 诊断，不生成可发布快照。

### 4.5 草稿可编辑源链路

```text
CreateDraft:
  Source(Format, SourceText, TemplateText?)
    → Compile → Valid?
    → Create RuleSetPublication(Draft, RuleSetJson=CanonicalJson)
    → Save RuleSetAuthoringDocument(PublicationId, Source)
    → Return DraftDto + CompilationResult

GetForEdit(publicationId):
  Load RuleSetAuthoringDocument + RuleSetPublication
    → Return { PublicationMeta, SourceFormat, SourceText, TemplateText, LastCanonicalJson }

UpdateDraftSource(publicationId, Source):
  Load Draft Publication（非 Draft 拒绝）
    → Compile → Valid?
    → Publication.UpdateDraftContent(CanonicalJson) + Update SourceDocument
    → Return updated DraftDto + CompilationResult
```

### 4.6 预览 / Dry-run 链路

```text
PreviewAsync(Source, Conditions, TraceLevel)
  → Compile (不落库)
  → RuleSetValidator
  → InMemorySingleSnapshotProvider(snapshot)
  → Core ParamEngineRuntime.EvaluateAsync(Conditions, RuleSetVersion=snapshot.Version)
  → PreviewResult { Parameters, RuleTraces, Diagnostics }
```

- 不创建/修改 `RuleSetPublication`，不保存 `RuleSetAuthoringDocument`；
- 与正式发布使用同一套编译结果/校验规则，保证预览与实际执行语义一致。

### 4.7 运行时消费链路（保持不变）

```text
EvaluationRequest
  → EvaluationPlanResolver 选 RuleSetPublication.Reference
  → ScopedRuleSetProvider.GetAsync(Reference)
  → RuleSetSnapshot（来自 RuleSetJson）
  → Core ParamEngineRuntime
  → EvaluationRunResult（含 P8-01/P8-02 Validation）
```

Authoring 不改变现有运行时链路，只改变/增加规则集进入 `RuleSetPublication` 之前的编写路径。

## 5. 各入口的样例数据

### 5.1 规范规则集 JSON 示例（完整 AST）

```json
{
  "version": "1.0.0",
  "schemaVersion": "1.0",
  "rules": [
    {
      "ruleId": "R-PREWASH-001",
      "priority": 10,
      "isActive": true,
      "stopOnMatch": false,
      "condition": {
        "$type": "and",
        "children": [
          {
            "$type": "comparison",
            "left": { "$type": "field", "path": "NeedWash" },
            "operator": "Equal",
            "right": { "$type": "literal", "value": true }
          },
          {
            "$type": "comparison",
            "left": { "$type": "field", "path": "FabricStructure" },
            "operator": "NotEqual",
            "right": { "$type": "literal", "value": "Knitted" }
          }
        ]
      },
      "actions": [
        {
          "targetParameter": "RequirementMode",
          "value": { "$type": "literal", "value": "Washed" }
        },
        {
          "targetParameter": "WashCycles",
          "value": { "$type": "literal", "value": 5 }
        }
      ]
    },
    {
      "ruleId": "R-PILLING-001",
      "priority": 20,
      "isActive": true,
      "stopOnMatch": false,
      "condition": {
        "$type": "and",
        "children": [
          { "$type": "exists", "value": { "$type": "field", "path": "TierCode" } },
          {
            "$type": "in",
            "value": { "$type": "field", "path": "TierCode" },
            "values": [
              { "$type": "literal", "value": "A" },
              { "$type": "literal", "value": "B" }
            ]
          }
        ]
      },
      "actions": [
        {
          "targetParameter": "PillingGradeOriginal",
          "value": {
            "$type": "switch",
            "discriminant": { "$type": "field", "path": "TierCode" },
            "cases": [
              { "when": { "$type": "literal", "value": "A" }, "then": { "$type": "literal", "value": "Alpha" } },
              { "when": { "$type": "literal", "value": "B" }, "then": { "$type": "literal", "value": "Beta" } }
            ],
            "default": { "$type": "literal", "value": "Other" }
          }
        }
      ]
    }
  ]
}
```

### 5.2 结构化 DTO / Builder 示例

```csharp
var model = new RuleSetAuthoringModel
{
    Version = "1.0.0",
    SchemaVersion = "1.0",
    Rules = new[]
    {
        new RuleAuthoringModel
        {
            RuleId = "R-PREWASH-001",
            Priority = 10,
            Condition = ConditionAuthoring.And(
                ConditionAuthoring.Equal(
                    ValueAuthoring.Field("NeedWash"),
                    ValueAuthoring.Literal(true)),
                ConditionAuthoring.NotEqual(
                    ValueAuthoring.Field("FabricStructure"),
                    ValueAuthoring.Literal("Knitted"))),
            Actions = new[]
            {
                ActionAuthoring.Assign("RequirementMode", ValueAuthoring.Literal("Washed")),
                ActionAuthoring.Assign("WashCycles", ValueAuthoring.Literal(5))
            }
        }
    }
};

var compilation = compiler.Compile(model);
```

编译产物是 Core `RuleSetSnapshot`；规范 JSON 结构与 5.1 中对应规则一致（字段顺序稳定、无 DTO 类型残留）。

### 5.3 人类友好 DSL 示例

```text
ruleset version "1.0.0" schemaVersion "1.0"

rule R-PREWASH-001 priority 10 isActive true stopOnMatch false
when NeedWash == true and FabricStructure != "Knitted"
then {
  RequirementMode = "Washed"
  WashCycles = 5
}

rule R-PILLING-001 priority 20 isActive true stopOnMatch false
when exists(TierCode) and TierCode in ["A", "B"]
then {
  PillingGradeOriginal = switch TierCode {
    "A" => "Alpha"
    "B" => "Beta"
    else => "Other"
  }
}
```

DSL 与 Core AST 的映射要点：
- `and/or/not` → `AndNode/OrNode/NotNode`
- `== != > >= < <=`、`contains/startsWith/endsWith/regex`、`tolerance`/`caseSensitive` → `ComparisonNode`
- `in [...]` → `InNode` + `LiteralExpression[]`
- `exists/isMissing/isNull/isEmpty` → 对应 Node
- `any/all` + 变量 → `AnyNode/AllNode`
- `if cond then A else B` → `IfExpression`
- `let x = v in ...` → `LetExpression/LetNode`
- `switch discr { ... else ... }` → `SwitchExpression`
- `map/filter/index/count`、函数调用、算术/一元运算 → 对应 Core 表达式
- `[]`/`{}` 字面量 → `ListExpression` / 对象值（若 Core 支持的字面量结构）

### 5.4 模板/宏 DSL 示例

```text
template PreWashEligible = NeedWash == true and FabricStructure != "Knitted"

ruleset version "1.0.0" schemaVersion "1.0"

rule R-PREWASH-001 priority 10
when PreWashEligible
then {
  RequirementMode = "Washed"
  WashCycles = 5
}
```

展开后规则 AST 与 5.1 中 `R-PREWASH-001` 完全一致；规范 JSON 中不出现 `PreWashEligible`。

## 6. 实际测试例说明（实现时落地）

测试工程：`ODM-NX Host/tests/OdmNx.Host.Authoring.Tests`（独立纯单元测试）+ `OdmNx.Host.Infrastructure.Tests`（持久化/发布联调）。

### T-A1：规范 JSON 编译、校验与预览

- **输入**：5.1 的 `SourceText`，`Format=CanonicalJson`；
- **调用**：`compiler.Compile(source)` → `RuleSetValidator` → `PreviewRunner`（Conditions = `{ NeedWash=true, FabricStructure="Woven", TierCode="A" }`，`TraceLevel=Rules`）；
- **断言**：
  - `IsValid == true`，`Diagnostics` 为空；
  - `Snapshot.Version == "1.0.0"`、`Rules.Count == 2`；
  - `CanonicalJson` 可重新反序列化为等价 `RuleSetSnapshot`；
  - `ContentHash` 等于 `SHA256(CanonicalJson)` 小写十六进制；
  - 预览 `Parameters`：`RequirementMode = "Washed"`、`WashCycles = 5`、`PillingGradeOriginal = "Alpha"`；
  - 预览 `RuleTraces` 两条均 `Matched = true`、`ReasonCode = "MATCHED"`；
  - 非法 schema（如 `priority=0` 或未知函数）返回 Core 校验诊断，`IsValid == false`。

### T-A2：结构化 DTO / Builder 编译

- **输入**：5.2 的 `RuleSetAuthoringModel`；
- **调用**：`compiler.Compile(model)`；
- **断言**：
  - `IsValid == true`；
  - `Snapshot.Rules[0].Condition` 为 `AndNode`，左支 `ComparisonNode(Equal, Field("NeedWash"), Literal(true))`，右支 `ComparisonNode(NotEqual, Field("FabricStructure"), Literal("Knitted"))`；
  - `Actions` 顺序保持 `RequirementMode`、`WashCycles`；
  - 与同内容 DSL/JSON 编译得到的 `RuleSetSnapshot` 结构相等（经过 JSON round-trip 后比较）；
  - DTO 空字段/非法枚举产生 `AUTHORING_DTO_INVALID`，不生成可发布快照。

### T-A3：DSL 编译与预览

- **输入**：5.3 的 DSL 文本；
- **调用**：`compiler.Compile(source)` → 校验 → Preview；
- **断言**：
  - `IsValid == true`；
  - 编译后的 `RuleSetSnapshot` 与 5.1 JSON 编译结果结构等价；
  - `R-PILLING-001` 的 `PillingGradeOriginal` 动作值类型为 `SwitchExpression`，`Cases` 两条、`Default = Literal("Other")`；
  - 预览输入 `{ NeedWash=true, FabricStructure="Woven", TierCode="B" }` 输出 `RequirementMode="Washed"`、`PillingGradeOriginal="Beta"`；
  - 预览输入 `{ NeedWash=true, FabricStructure="Knitted", TierCode="A" }` 时第一条不命中、第二条命中；
  - DSL 语法错误（去掉 `then`）返回 `AUTHORING_DSL_SYNTAX`，含准确 `Line`/`Column`，`IsValid == false`。

### T-A4：模板/宏展开

- **输入**：5.4 模板 DSL；
- **调用**：`compiler.Compile(source)`；
- **断言**：
  - `IsValid == true`；
  - 编译结果 `CanonicalJson` 不包含 `PreWashEligible` 字符串；
  - 展开后的 `Condition` 与手写 `NeedWash == true and FabricStructure != "Knitted"` 的 AST 结构相等；
  - 未定义模板生成 `AUTHORING_MACRO_NOT_FOUND`；
  - 递归模板（A 引用 B、B 引用 A）生成 `AUTHORING_MACRO_EXPANSION_ERROR` 且不会栈溢出。

### T-A5：草稿源保存、回显与更新

- **前置**：Host InMemory/EF 测试数据库，空 `rule_set_publications` / `rule_set_authoring_documents`；
- **步骤**：
  1. `CreateDraftAsync` 使用 5.3 DSL（`WashCycles=5`）创建 `TestItem:DIM_001@1.0.0` 草稿；
  2. 断言 `RuleSetPublication.Status=Draft`、`RuleSetJson` 为规范 JSON、源文档 `Format=Dsl`、`SourceText` 原样保存；
  3. `GetForEditAsync` 返回同一源文本/模板；
  4. `UpdateDraftSourceAsync` 把 DSL 改成 `WashCycles=6`；
  5. 断言 `RuleSetJson`/`ContentHash` 变化且包含 `"value":6`，源文档已更新；
  6. 发布/激活后 `ScopedRuleSetProvider.GetAsync("...@1.0.0")` 返回新快照，预览/运行时 `WashCycles=6`；
  7. 对已 Published/Active 快照执行更新源被拒绝（`HOST_DOMAIN_RULE_VIOLATION`），不允许修改已发布内容。
- **注意**：编译失败（如 DSL 语法错误）时不写入/不更新发布内容，返回诊断。

### T-A6：预览不落库

- **调用**：`PreviewAsync(Source=5.3 DSL, Conditions, TraceLevel=Rules)`；
- **断言**：
  - 返回 `Parameters`/`RuleTraces`/`Diagnostics`；
  - `rule_set_publications` 与 `rule_set_authoring_documents` 行数保持 0；
  - 预览不生成 `RuleSetPublicationId`，不改变现有发布快照。

### T-A7：发布后运行时一致性

- 通过 Authoring 创建并发布 `TestItem:DIM_001@1.0.0`；
- 构造现有 `EvaluationOrchestrator.EvaluateAsync(new EvaluationRequest{...})`，让 plan 层引用该 publication；
- 断言运行时 `Parameters` 与 Authoring 预览同一输入的 `Parameters` 一致（数值按 Core 归一化后比较），并生成对应 `RuleExecutions` Trace。
- 说明：此用例验证 Authoring 只生成规范 AST 快照，不改变 Phase 7 运行时链路。

## 7. DSL 语法覆盖范围（v1）

```text
document      := template* ruleset rule+
template      := "template" IDENT "=" condition
ruleset       := "ruleset" "version" STRING "schemaVersion" STRING
rule          := "rule" IDENT "priority" INT ("isActive" BOOL)? ("stopOnMatch" BOOL)?
                 "when" condition "then" "{" action+ "}"
action        := IDENT "=" value
condition     := orExpr
orExpr        := andExpr ("or" andExpr)*
andExpr       := notExpr ("and" notExpr)*
notExpr       := "not" notExpr | primaryCondition
primaryCondition := comparison | "exists" "(" value ")" | "isMissing" "(" value ")"
                 | "isNull" "(" value ")" | "isEmpty" "(" value ")"
                 | "any" "(" value "," IDENT ":" condition ")"
                 | "all" "(" value "," IDENT ":" condition ")"
                 | "between" "(" value "," value "," value ("," "includeLower" BOOL)? ("," "includeUpper" BOOL)? ")"
                 | "let" IDENT "=" value "in" condition
                 | "(" condition ")"
comparison    := value COMP_OP value ("tolerance" NUMBER)? ("caseSensitive" BOOL)?
value         := literal | field | functionCall | arithmetic | unary
                 | "if" condition "then" value "else" value
                 | "switch" value "{" switchCase+ ("else" "=>" value)? "}"
                 | "let" IDENT "=" value "in" value
                 | "[" value* "]"
                 | "map" "(" value "," IDENT "=>" value ")"
                 | "filter" "(" value "," IDENT "=>" condition ")"
                 | "index" "(" value "," value ")"
```

说明：
- 逻辑运算优先级：`not > and > or`；比较运算左右两侧为值表达式；
- 函数调用白名单沿用 Core `RuleSetValidator`（如 `abs`、`dateadd`、`datediff`、`formatdate`、`join`、`distinct`、`regexextract` 等，以 Core 实际注册函数为准）；
- 行注释 `// ...` 与块注释 `/* ... */`；
- DSL 语法与 Core AST 的映射由 lowering 单元测试逐节点覆盖，不允许在 DSL 层新增 Core 不存在的语义。

## 8. 实现拆分建议（Authoring 候选组）

| ID | 内容 | 产出 |
|---|---|---|
| A1 | `OdmNx.Host.Authoring` 项目骨架 + Contracts/诊断码 + 依赖边界测试 | 可编译空模块、架构测试 |
| A2 | 规范 JSON 入口 + 确定性规范化 JSON/哈希 + `RuleSetValidator` 适配 | JSON 编译/校验测试 |
| A3 | 结构化 DTO / Builder 全量 Core AST 映射 | DTO/Builder 编译测试 |
| A4 | DSL Lexer/Parser/Lowering + 行列诊断 + 语法覆盖测试 | DSL 编译/错误测试 |
| A5 | 模板/宏解析、递归展开、循环/未定义诊断 | 模板测试 |
| A6 | 预览 Dry-run（内存 provider + Core runtime） | 预览测试 |
| A7 | Host Application Authoring 用例 + `RuleSetAuthoringDocument` 持久化/回读/更新 + 发布联调 | 草稿/源编辑/运行时一致性测试 |

## 9. 暂不包含

- 旧 `ConditionPattern` / `Formula` / `ParamRule` 的规则转换不实施（P8-09 已废弃）；仅保留 P8-10 旧主数据导入（不含规则）；
- 自然语言模糊解析/LLM 翻译（首版以确定性 DSL 为人类友好入口；后续如需可增加前端适配）；
- 前端规则编辑器/UI；
- `CheckListItem` 适配与旧 Web 组合根切换。

## 10. 实现状态（A1 ~ A7 已完成）

- 新增独立纯类库：`src/OdmNx.Host.Authoring`（仅引用 `ParamEngine.Core` / `ParamEngine.Application`）
- 规范 JSON / 结构化 DTO+Builder / DSL 三种编译入口及预览已实现；
- DSL 已支持条件节点（and/or/not/comparison/in/exists/isMissing/isNull/isEmpty/any/all/between/let）、值表达式（literal/field/variable/function/arithmetic/unary/count/if/let/index/list/map/filter/switch）及 `template` 编译期展开；
- Host Application 新增 `RuleAuthoringApplicationService`（CreateDraft / UpdateSource / GetForEdit / Preview）、`RuleSetAuthoringDocument` 聚合与仓储、EF 配置、迁移 `AddRuleSetAuthoringDocuments` 与 SQL；
- 测试：
  - `tests/OdmNx.Host.Authoring.Tests`：4 个测试覆盖 JSON、DTO/Builder、DSL/预览/诊断、模板展开/缺失/循环；
  - `tests/OdmNx.Host.Infrastructure.Tests/RuleAuthoringPersistenceTests.cs`：2 个测试覆盖预览不落库、草稿源保存/回显/更新、发布后运行时一致性、非法源不落库；
  - `tests/OdmNx.Host.Infrastructure.Tests/StandardLogicFixtureTests.cs`：1 个端到端测试，将《标准逻辑解读-v1.xlsx》中的 AATCC TM8、ISO 105-X12、ISO 6330、AATCC TM135 代表性逻辑转换为 Core RuleSet JSON（见 `tests/fixtures/standard-logic/`），经 Authoring 草稿 → Publication → Host EvaluationOrchestrator → Core Runtime 验证；
  - **Authoring 期严格目标参数语义校验（已实现）**：`RuleAuthoringApplicationService` 在 Preview / CreateDraft / UpdateSource 编译通过后，校验所有 `AssignAction.TargetParameter` 必须存在且为 Active `ParamDefinition`；缺失/未激活直接阻断并返回 `PARAM_DEFINITION_NOT_FOUND` / `PARAM_DEFINITION_INACTIVE` 诊断；例外：`CapabilityProvider.*` 为宿主内部能力选择控制键，不属于业务参数定义，不参与该 strict 校验（见 `docs/14-capability-provider-selection.md`）；
  - **实际 Pilling 案例（已补充）**：`tests/fixtures/standard-logic/pilling-cycle-sfl-ngb-10001*.dsl`（名称枚举版 + 纤维库属性类别版）；Mode 默认值通过 TestItem 需求 `UseDefault = "Original-Sample Mode"` 表达，PillingCycle 输出数值并通过 `ParamDefinition.Unit = "revs"` 表达单位；
  - 当前全解决方案共 **73** 个测试通过（Domain 24 / Authoring 6 / Application 12 / Infrastructure 31）。

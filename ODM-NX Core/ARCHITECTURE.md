# ODM-NX Core 架构说明

本目录是 ParamEngine 迁出 NX-lims 后的独立模块工作区。目标是：

- 计算核心与 NX-lims / ODM 宿主解耦；
- 可使用独立数据库 schema 和独立测试；
- 表达式树、规则运行、版本发布可持续演进；
- 通过 Adapter 接入宿主，不反向依赖宿主聚合。

## 1. 项目结构

```text
ODM-NX Core/
├── ARCHITECTURE.md
├── ROADMAP.md
├── AGENTS.md
├── docs/
│   ├── 01-dependency-inventory.md
│   ├── 02-expression-tree.md
│   ├── 03-database-schema.md
│   ├── 04-integration-contract.md
│   └── 05-testing-and-migration.md
├── contracts/
│   ├── condition-tree.v1.schema.json
│   └── evaluation-contract.v1.json
├── database/
│   ├── schema-v1.sql
│   └── legacy-mapping.md
├── fixtures/rules-regression/
├── src/
│   ├── ParamEngine.Core/
│   │   ├── Expressions/      # ValueExpression + ConditionNode + 求值器
│   │   ├── Evaluation/       # Request/Result、字段上下文、值比较、AssignAction
│   │   ├── Ports/            # 规则集提供等端口
│   │   └── Abstractions/     # Telemetry 等纯抽象
│   ├── ParamEngine.Application/
│   │   ├── Contracts/        # IParamEngineRuntime 等用例入口
│   │   └── Evaluation/       # 规则集编排、Trace 生成
│   ├── ParamEngine.Infrastructure/
│   │   ├── Persistence/      # 独立 DbContext / EF 映射骨架
│   │   └── Adapters/         # JSON 文件 provider 等适配器
│   └── ParamEngine.Api/      # 可选薄 API Host
└── tests/
    └── ParamEngine.Tests/    # 纯核心与运行时测试模板
```

## 2. 依赖方向（必须单向）

```text
ParamEngine.Api ──────┐
                      ├──► ParamEngine.Infrastructure ──► ParamEngine.Core
                      ├──► ParamEngine.Application ─────► ParamEngine.Core
                      └──► ParamEngine.Core
```

- `Core` 只能依赖 BCL / System.Text.Json（当前实现仅 BCL + System.Text.Json）；
- `Application` 依赖 `Core`，通过接口端口调用外部能力；
- `Infrastructure` 实现 `Core`/`Application` 端口，可依赖 EF Core；
- `Api` 只做协议适配和组装，不放业务规则；
- 宿主（NX-lims/ODM）Adapter 不放进 Core，负责宿主实体 ↔ 模块 Request/Result 的转换。

## 3. 运行链路

```text
Host Adapter
  ├─ 组装 ParamEvaluationRequest（conditions、testItemId、standardIds、ruleSetVersion）
  ▼
IParamEngineRuntime.EvaluateAsync
  ├─ IParamRuleSetProvider.GetAsync(version)   // 实际来自 rule_set_versions 或文件
  ├─ RuleSetValidator.Validate(snapshot)       // 失败抛 RuleSetValidationException
  ├─ 过滤 active 规则，按 Priority + RuleId 排序
  ├─ IConditionEvaluator.Evaluate(conditionTree, ConditionContext)
  ├─ 命中后按 Actions 顺序求值 ValueExpression 并写参数（含 DefaultValue/IsRequired）
  ├─ 产出 RuleMatchTrace（含 Warnings）
  └─ 返回 ParamEvaluationResult
  ▼
Host Adapter 将 parameters 写回宿主 ParamSet，并按需保存 ruleSetVersion / Trace
```

## 4. 关键设计决策

### 4.1 核心与宿主解耦

Core 不出现 `CheckList`、`CheckListItem`、`TestItem`、`Buyer`、`Order`、`Standard` 等宿主聚合类型；外部标识作为字符串传入。条件池不再绑定 `CheckListId`，改为请求中的 `conditions` 字典。

### 4.2 表达式树替代固定分桶

`ConditionPattern` 的 `EqualMatches/ComparisonMatches/InMatches/CompositeMatches/AssignMatches` 将迁移为新 AST；详见 `docs/02-expression-tree.md`。旧结构只保留为迁移转换器输入。

AST 分为三层：

- `ValueExpression`：字面量、字段引用、函数、算术、变量、集合计数、条件取值 `if`、变量绑定 `let`、索引 `index`、列表/映射/过滤/switch；
- `ConditionNode`：And/Or/Not、Compare（支持容差与大小写选项）、In、空值谓词、Any/All、Between、Let；
- `AssignAction`：命中后的参数写入动作（支持默认值与必填告警、规则内动作链），与条件判断解耦。

配套 `ExpressionDescriber` 提供 AST 的确定性人类可读描述；`RuleSetValidator` 在求值前做结构与作用域校验。

### 4.3 三值逻辑与空值谓词

字段缺失、字段路径缺失、类型无法转换时返回 `Unknown`；只有 `True` 才命中规则。空值区分 `IsMissing / IsNull / IsEmpty / Exists`，避免将“数据缺失”误判为“普通不匹配”或经 `Not` 错误变成命中。

### 4.4 独立数据库与版本化快照

模块独立 schema `param_engine`（`database/schema-v1.sql`）。运行时读取已发布且不可变的 `rule_set_versions` 快照；草稿编辑与线上计算隔离。模块不使用跨库外键。

### 4.5 宿主适配器边界

推荐进程内调用 `IParamEngineRuntime`；`ParamEngine.Api` 作为可选的 HTTP 薄壳。生产规则提供者应实现 `IParamRuleSetProvider` 读取数据库，`JsonFileRuleSetProvider` 仅用于模板/测试。

## 5. v1 固定语义与待决策项

### 5.0 边界原则：核心计算不可变，外层协议可小幅演进

- `ParamEngine.Core` 的计算语义（AST 节点、求值逻辑、三值逻辑、确定性/无状态约束、静态校验）是纯净核心，**不因宿主外层领域模型/外壳变化而修改**；
- 当宿主外壳或外层模型变化较大时，允许小幅调整 `ParamEngine.Application` 层的交换字段/请求响应协议（以新增、可选、兼容方式优先），但必须同步 `contracts/evaluation-contract.v1.json` 与 `docs/04-integration-contract.md` 并保持版本化；
- 宿主概念（TestItem/Standard/Buyer/Applicability/N/A 等）始终留在宿主与 Application 边界之外，不进入 Core 求值逻辑。

已固定（用于模板和回归基线）：

- 规则按 `Priority` 升序、`RuleId` 升序执行；
- `StopOnMatch` 命中后全局停止（沿用旧引擎）；
- 单条规则异常记录 Trace 后跳过，继续后续规则；
- `Actions` 中取值成功才写参数；缺失时使用 `DefaultValue`，必填失败记录 `Warnings`；同一规则内后续动作可读取前面动作写入的参数，但不会回流到后续规则条件上下文；
- 多条规则写同一参数时按执行顺序后写覆盖前写（v1 固定）；
- `RuleTrace` 记录所有被检查的规则及原因；
- `ValueExpression` 内置函数白名单与 `Regex` 超时限制，禁止任意代码执行；内置函数均为确定性（不读取系统时钟/随机数）；
- 字符串比较默认忽略大小写，可由比较节点 `caseSensitive` 切换；集合与字典使用递归深度相等；
- `Unknown` 在 `Any/All` 中参与三值合并，不作为 `True` 计入 `Count`。

待业务确认（见 `docs/01-dependency-inventory.md` 与 `docs/03-database-schema.md`）：

- 旧 `CompositeCondition.FieldNames` truthy 语义的精确迁移；
- 多 `AssignMatches` 的写入目标规则；
- `EngineLayer` 的调度含义；
- `condition_pools` 是否由模块保存；
- 规则集按全局版本还是按 testItem/standard/buyer 矩阵发布。

## 6. 后续架构演进

1. 将旧版 `ConditionPattern` 转换器和旧 `ValueComparer` 差分测试加入模块；
2. 把规则集加载升级为数据库 provider + 编译计划缓存 + 字段索引；
3. 增加规则集发布/激活/回滚 Application 用例和审计；
4. 补充架构测试，防止宿主/EF/OpenXml 依赖回流；
5. 将真实 NX-lims 规则样本纳入回归基线后，再替换旧调用点。

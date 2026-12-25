# 表达式树与规则语义 (v1 草案)

对应 JSON Schema：

- 条件/值表达式：`contracts/condition-tree.v1.schema.json`
- 规则集与动作：`contracts/rule-set.v1.schema.json`

对应实现：

- `src/ParamEngine.Core/Expressions/ValueExpression.cs`
- `src/ParamEngine.Core/Expressions/ConditionNode.cs`
- `src/ParamEngine.Core/Expressions/ConditionEvaluator.cs`
- `src/ParamEngine.Core/Evaluation/Models.cs`

## 1. 三层模型

表达式树按职责分为三层，避免把“值计算”“布尔判断”“命中动作”混成同一个节点类型。

### 1.1 ValueExpression（值表达式，产出值）

| 节点 | JSON `$type` | 语义 |
|---|---|---|
| `LiteralExpression` | `literal` | 常量：字符串、数字、布尔、null |
| `FieldExpression` | `field` | 从条件上下文取值，支持 `A.B.C` 路径 |
| `VariableExpression` | `variable` | 量词绑定的局部变量，如 `Any` 的 `item` |
| `FunctionExpression` | `function` | 内置确定性函数，参数也是 `ValueExpression` |
| `ArithmeticExpression` | `arithmetic` | `+ - * / %` 二元算术 |
| `UnaryExpression` | `unary` | 一元运算（v1：`Negate`） |
| `CountExpression` | `count` | 统计集合数量，可带 `itemVariable` + `predicate` |
| `IfExpression` | `if` | 条件取值：`condition` 为 True 求 `then`，为 False 求 `else`，为 Unknown 返回 Unknown |
| `LetExpression` | `let` | 绑定局部变量 `name = value`，在 `body` 中通过 `VariableExpression` 引用 |
| `IndexExpression` | `index` | 字典/JSON 对象按键（忽略大小写）、列表/数组/字符串按下标访问；不存在返回 Missing |
| `ListExpression` | `list` | 按顺序求值各项并返回列表；任一元素未解析则传播该结果 |
| `MapExpression` | `map` | 对集合每项绑定 `itemVariable`，求值 `body` 并返回结果列表 |
| `FilterExpression` | `filter` | 对集合每项绑定 `itemVariable`，仅保留 `predicate` 为 True 的元素 |
| `SwitchExpression` | `switch` | 按顺序匹配第一个与 `discriminant` 相等的 case；未命中用 `default`；case 无法解析且无匹配返回 Unknown |

### 1.2 ConditionNode（布尔条件，产出 True/False/Unknown）

| 节点 | JSON `$type` | 语义 |
|---|---|---|
| `AndNode` | `and` | 全部成立；三值短路 |
| `OrNode` | `or` | 任一成立；三值短路 |
| `NotNode` | `not` | `True ↔ False`，`Unknown → Unknown` |
| `ComparisonNode` | `comparison` | `left op right`，两侧均为 `ValueExpression`；可选 `tolerance` 用于数值 Equal/NotEqual，可选 `caseSensitive` 控制字符串大小写敏感 |
| `InNode` | `in` | 值属于候选值集合 |
| `ExistsNode` | `exists` | 值解析成功且不为 null |
| `IsMissingNode` | `isMissing` | 字段路径不存在 |
| `IsNullNode` | `isNull` | 字段存在且值为 null |
| `IsEmptyNode` | `isEmpty` | 值为 null、空白字符串或空集合 |
| `AnyNode` | `any` | 集合中存在满足谓词的元素 |
| `AllNode` | `all` | 集合中所有元素满足谓词（空集合为 True） |
| `BetweenNode` | `between` | `lower <= value <= upper`；`includeLower/includeUpper` 控制开闭边界，默认均包含 |
| `LetNode` | `let` | 条件层局部变量绑定：`value` 未解析返回 Unknown，否则在扩展作用域内求值 `body` |

### 1.4 比较容差与大小写

`comparison` 可选 `tolerance`（非负数值）：

- 仅对 `Equal / NotEqual` 生效；`|left - right| <= tolerance` 视为相等；
- 操作数无法转为数值、容差为负或与其他操作符组合时，求值返回 `Unknown`；
- 静态校验器会提前报告 `comparison.tolerance.negative` / `comparison.tolerance.unsupportedOperator`。

`comparison` 可选 `caseSensitive`（默认 `false`）：

- 作用于字符串 `Equal / NotEqual`、`Contains / StartsWith / EndsWith` 与 `Regex`；
- 默认忽略大小写（`OrdinalIgnoreCase`）；开启后使用 `Ordinal` 且 Regex 不附加 `IgnoreCase`；
- 非字符串比较（数值、日期、集合深度相等）不受该开关影响。

### 1.5 索引、列表与集合变换

- `index`：字典按字符串键查找（忽略大小写），列表/数组按非负整数下标，字符串按下标返回单字符；键/下标不存在返回 `Missing`，容器类型不支持或下标非法返回 `Failed`；
- `list`：构造新列表，可用于组合多个计算值再交给 `join` 等函数；
- `map` / `filter`：绑定局部变量遍历集合，`map` 返回结果列表，`filter` 仅保留谓词为 `True` 的项（`Unknown/False` 不进入结果）；
- `switch`：等价于多分支 `If`，按顺序匹配相等值；`default` 缺省且无匹配时返回 `Failed`；存在无法求值的 case 且未命中时返回 `Unknown`。

### 1.6 人类可读描述

`ParamEngine.Core.Explanation.ExpressionDescriber` 提供 `Describe(ConditionNode)` / `Describe(ValueExpression)`：
只读 AST、不求值，生成确定性可读文本（如 `(FiberDominantType == "Synthetic" AND FiberContent.Polyester >= 50)`），供规则展示、审核与迁移差异定位使用。

### 1.3 AssignAction（命中动作，在条件为 True 后执行）

```json
{
  "targetParameter": "BuyerCode",
  "value": {
    "$type": "function",
    "name": "upper",
    "arguments": [{ "$type": "field", "path": "BuyerCode" }]
  },
  "isRequired": true,
  "defaultValue": "UNKNOWN"
}
```

- `value` 是 `ValueExpression`；**Transformer 就是 `FunctionExpression`**，不再单独维护一套赋值转换语法；
- 条件为 True 后按 `actions` 数组顺序执行；
- 取值 `Resolved`：写入目标参数；
- 取值 `Missing/Failed` 且存在 `DefaultValue`：写入默认值；
- 取值 `Missing/Failed` 且没有默认值：跳过；`IsRequired = true` 时在 `RuleMatchTrace.Warnings` 记录原因；
- 多个 action 可按顺序写多个参数，为后续字段间依赖预留能力。

## 2. 三值与空值语义

### 2.1 条件三值逻辑

| 场景 | 结果 |
|---|---|
| 比较/In 的操作数 Missing/Failed | `Unknown` |
| `And(False, x)` | `False` |
| `And(True, Unknown)` | `Unknown` |
| `Or(True, x)` | `True` |
| `Or(False, Unknown)` | `Unknown` |
| `Not(Unknown)` | `Unknown` |
| 条件为 `True` | 命中；`Unknown`/`False` 不命中，但 Trace 区分原因 |

### 2.2 空值谓词的精确区别

| 上下文状态 | `IsMissing` | `IsNull` | `IsEmpty` | `Exists` |
|---|---:|---:|---:|---:|
| 字段不存在 | True | False | False | False |
| 字段存在，值为 null | False | True | True | False |
| 字段存在，值为 `""` / 空白 | False | False | True | True |
| 字段存在，值为空集合 | False | False | True | True |
| 字段存在，非空值 | False | False | False | True |
| 值表达式 Failed | Unknown | Unknown | Unknown | Unknown |

业务上常见的“未填写”应按具体语义组合，例如：

- “未填写该字段” = `IsMissing(A) OR IsNull(A) OR IsEmpty(A)`；
- “字段存在但为空” = `Exists(A) AND IsEmpty(A)`；
- 不要把缺失静默当作 `false`，否则 `Not` 会把缺失变成命中。

`EvaluationValue` 状态说明：

- `Resolved`：求值成功（值可以是 null）；
- `Missing`：字段或变量不存在；
- `Failed`：函数参数、类型转换、除零等执行错误；
- `Unknown`：依赖的条件为 Unknown（典型为 `IfExpression`），在条件层表现为 Unknown、动作层不写入并走默认值/必填告警路径。

### 2.3 旧引擎兼容注意

旧 `ConditionPattern` 中 `TryGet` 缺失返回 `false`、`CompositeMatches` 缺失被当作 `false`，再经过 `Not` 可能变成 `true`。新引擎的三值语义**不会自动复刻这个行为**；旧规则迁移时必须在转换器中显式补 `IsMissing` / `IsNull` / `IsEmpty` / `Exists`，并在双跑对比中登记差异。

## 3. 值比较与类型转换

统一由 `ValueCoercion` 定义：

1. 空值判断优先：两边均为空视为 equal；单边为空 `Equal` 为 false、`NotEqual` 为 true，其他比较为 `Unknown`；
2. 布尔：至少一边是 boolean-like 时按布尔比较；
3. 数值：可转 `decimal` 时按数值比较（`60` 与 `"60"` 相等）；
4. 日期：可转日期时按时间比较（`DateTimeOffset` 统一转为 UTC）；
5. 集合/字典深度相等：集合按顺序逐项递归比较，字典按键值递归比较（键忽略大小写）；递归深度上限 32 防止循环引用；
6. 字符串相等与 `Contains/StartsWith/EndsWith/Regex`：默认忽略大小写，可通过比较节点 `caseSensitive` 切换；`Regex` 使用 100ms 超时且 `CultureInvariant`；
7. `Contains` 的比较语义按左侧类型分派：字典 → 判断键是否存在；集合 → 判断元素深度相等；其余 → 字符串子串；
8. `StartsWith/EndsWith/Regex` 对集合/字典操作数返回 `Unknown`，避免把容器转成类型名参与比较；
9. 无法收敛或操作数 Missing/Failed：返回 `Unknown`，不抛异常；
10. 输出到宿主的参数值统一 `Normalize` 为 CLR 标量/字典/列表。

字段路径访问支持嵌套对象（`FiberContent.Polyester`）、`JsonElement` 对象、大小写不敏感字典与非泛型字典；`index` 表达式支持列表下标与字典键访问。

## 4. 内置函数（v1 白名单）

`FunctionExpression` 的名字大小写不敏感。未列入白名单的函数返回 `Failed`（条件层表现为 `Unknown`）。白名单与参数个数约束集中在 `BuiltinFunctions`，求值器与静态校验器共用。

### 4.1 数值函数

| 函数 | 参数 | 说明 |
|---|---|---|
| `abs` | 1 个数值 | 绝对值 |
| `round` | 数值 + 可选小数位（0..28） | 银行家舍入（`MidpointRounding.ToEven`） |
| `floor` / `ceiling` | 1 个数值 | 向下/向上取整 |
| `min` / `max` / `sum` / `avg` | 1 个集合，或 1 个以上标量数值 | 聚合；空集合或非数值元素返回 `Failed` |

### 4.2 字符串函数

| 函数 | 参数 | 说明 |
|---|---|---|
| `trim` / `upper` / `lower` | 1 个字符串 | 字符串转换，null 视为失败 |
| `len` / `length` | 字符串或集合 | 长度 |
| `concat` | 任意个参数 | 按顺序拼接为 invariant 字符串（null 视为空串） |
| `replace` | 文本、旧值、新值、可选 caseSensitive | 默认大小写不敏感替换；第 4 参数为 true 时大小写敏感，null 参数失败 |
| `join` | 集合、分隔符 | 把元素转为 invariant 字符串后拼接（null 元素按空串） |
| `split` | 文本、非空分隔符 | 拆分字符串并返回字符串列表 |
| `substring` | 文本、起始下标、可选长度 | 0 起始截取；越界返回 `Failed` |
| `regexextract` | 文本、正则、可选分组号、可选 caseSensitive | 返回第一个匹配的指定分组，无匹配返回 null；非法表达式/超时/分组越界返回 Failed |

### 4.3 集合与类型转换

| 函数 | 参数 | 说明 |
|---|---|---|
| `count` | 1 个集合 | 集合计数 |
| `distinct` | 1 个集合 | 按首次出现顺序去重（深度相等，忽略大小写） |
| `first` / `last` | 1 个集合 | 首/尾元素；空集合返回 Missing |
| `union` | 两个集合 | 去重并集（保持左右首次出现顺序） |
| `intersect` | 两个集合 | 交集（去重，保持左集合顺序） |
| `tostring` | 任意值 | 转为 invariant 字符串（null → null） |
| `todecimal` | 任意可转数值 | 转为 decimal |
| `toint` | 任意可转数值 | 转为 Int32（截断，越界失败） |
| `todate` | 可解析日期、可选精确格式 | 未提供格式时按 InvariantCulture / RoundtripKind 解析；提供格式时按 `TryParseExact` 严格解析，避免歧义日期猜测 |
| `coalesce` | 任意个参数 | 返回第一个 Resolved 且非 null 的参数；全部为 null 返回 null |

### 4.4 日期/时间函数（确定性）

核心不提供 `now` / `today` 等读取系统时钟的函数，保证同一快照 + 同一输入总得到相同结果；当前日期应由宿主作为条件传入。

| 函数 | 参数 | 说明 |
|---|---|---|
| `dateadd` | 日期、整数 amount、unit | unit：`year(s)/month(s)/day(s)/hour(s)/minute(s)/second(s)`；越界返回 `Failed` |
| `datediff` | later、earlier、unit | `day(s)/hour(s)/minute(s)/second(s)` 返回精确小数差；`month(s)/year(s)` 返回向零截断的完整日历月/年数（整数） |
| `datepart` | 日期、part | `year/month/day/hour/minute/second/dayofweek`（Sunday=0） |
| `formatdate` | 日期、pattern | 使用 InvariantCulture 按 .NET 格式字符串输出 |

算术表达式仅支持数值：`Add / Subtract / Multiply / Divide / Modulo`；除数为 0 或溢出返回 `Failed`。

## 5. 集合量词

`AnyNode` / `AllNode` / `CountExpression` 通过 `itemVariable` 绑定当前元素，在谓词内通过 `VariableExpression`（或字段路径首段）访问。

语义：

- 集合解析失败或不是集合：条件返回 `Unknown`；
- 空集合：`Any = False`，`All = True`，`Count = 0`；
- 谓词出现 `Unknown` 且没有决定性结果时，`Any`/`All` 返回 `Unknown`；
- `CountExpression` 只统计谓词为 `True` 的元素（`Unknown` 不计入，后续可增加严格模式开关）；
- 建议限制嵌套深度和集合大小，避免规则不可控。

示例：`Count(FiberList, item, item ∈ {Cashmere, Alpaca, Wool, Silk}) > 0` 对应 JSON：

```json
{
  "$type": "comparison",
  "left": {
    "$type": "count",
    "collection": { "$type": "field", "path": "FiberList" },
    "itemVariable": "item",
    "predicate": {
      "$type": "in",
      "value": { "$type": "variable", "name": "item" },
      "values": [
        { "$type": "literal", "value": "Cashmere" },
        { "$type": "literal", "value": "Alpaca" },
        { "$type": "literal", "value": "Wool" },
        { "$type": "literal", "value": "Silk" }
      ]
    }
  },
  "operator": "GreaterThan",
  "right": { "$type": "literal", "value": 0 }
}
```

## 6. 规则执行顺序

- 只执行 `RuleDefinition.IsActive = true` 的规则；
- 排序：`Priority` 升序，再按 `RuleId` 升序保证确定性；
- 条件为 `True` 才执行 `Actions`；
- `Actions` 按数组顺序执行，后一个动作可以通过 `FieldExpression` 读取同一规则内前一个动作已写入的参数（派生上下文）；但动作写入不会回流到后续规则的条件上下文（跨规则依赖由宿主多轮调用编排）；
- `StopOnMatch = true`：命中后**全局停止**本规则集（沿用旧引擎语义，v1 固定）；
- 单条规则异常：捕获并记录 Trace，继续执行后续规则；
- 多条规则写入同一目标参数时保持 v1 的“按执行顺序后写覆盖前写”语义；
- Trace 包含：规则 Id、主参数名、优先级、条件结果、是否命中、已赋值参数、警告、稳定原因码 `reasonCode`（`MATCHED` / `NOT_MATCHED` / `UNKNOWN` / `RULE_EXECUTION_FAILED`）与人类可读原因。

## 7. 版本与演进

- 表达式树与规则集 JSON 带 `schemaVersion`（当前 `1.0`）；
- 旧 `ConditionPattern` 不直接进入新运行时，由迁移器转换为 v1 AST（见 `database/legacy-mapping.md`）；
- 新节点/函数以新增 `$type` 或函数名的方式扩展；破坏性语义变化提升主版本并提供转换器；
- 当前 v1 已完成：值表达式层、字段间比较、空值谓词、字符串/Regex、函数/算术、集合量词、条件取值 `if`、局部变量绑定 `let`、`between` 区间、数值比较容差、大小写敏感开关、索引/列表/Map/Filter/Switch、集合与字符串函数、日期/时间确定性函数、集合/字典深度相等、AssignAction（含 DefaultValue/IsRequired/Warnings、规则内动作链）、Trace、规则集静态校验器、人类可读表达式描述。

## 8. 规则集静态校验

`ParamEngine.Core.Validation.RuleSetValidator` 在求值前做确定性结构校验，`ParamEngineRuntime` 默认在加载快照后调用，失败时抛出 `RuleSetValidationException`：

- 规则集 `version` 非空、`schemaVersion` 必须等于 `1.0`；
- `ruleId` 非空且唯一，`priority >= 0`；
- 动作目标参数非空、动作数量不超过上限；
- 条件/值表达式非空、逻辑节点子列表非空；
- 字段路径与变量名非空，`VariableExpression` 必须由外层量词、`map`/`filter` 或 `let` 绑定；
- 函数必须在白名单内且参数个数合法；
- 比较容差为非负且只用于 Equal/NotEqual；
- `index`/`list`/`map`/`filter`/`switch` 的子表达式非空、case 配置完整；
- 单规则 AST 深度（默认 32）、节点数（默认 2000）、动作数（默认 100）不超过上限。

校验错误包含稳定错误码、规则 Id 与 AST 路径，便于规则编辑器与导入工具定位问题。

## 9. 后续仍需补齐

- 参数/类型契约（`ParamDefinition` / `ParamSchema`）及其静态字段/类型校验（涉及宿主协议，后续与宿主侧共同设计）；
- 逐节点求值解释 Trace（当前仅到规则级，另有 AST 人类可读描述）；
- 显式跨规则参数冲突策略/告警（当前为按执行顺序覆盖）；
- 规则间链式依赖（由宿主多轮调用编排，不在 Core 内建状态机）；
- 规则集编译计划、字段索引与缓存；
- 自然语言 Parser 直接产出本 AST 并附带校验与解释（工具层扩展）。

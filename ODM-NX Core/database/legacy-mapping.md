# NX-lims 旧表 → ParamEngine 独立表映射

目标：保留旧数据可导入，但切断模块与 NX-lims 聚合/外键的耦合。迁移前先跑旧引擎基线，迁移后逐条对比。

## 1. 表映射

| NX-lims 旧表 | 模块新表 | 说明 |
|---|---|---|
| `basic_formula` | `param_engine.formulas` | `formula_id` → `id`；`version`/`effective_date` 原样；`condition_fields` 保持 JSON 字符串 |
| `basic_param_structure` | `param_engine.param_structures` | `param_structure_id` → `id`；`schema`、`allowed_value` 保持 JSON |
| `basic_param_rule` | `param_engine.param_rules` | 关键转换：`condition_pattern` → `condition_tree_json`，见 §3 |
| `basic_standard_family` | `param_engine.standard_families` | 仅保留标准族自身定义；`standard_family_code` 外部语义由宿主映射 |
| `formula_standardfamily` | `param_engine.formula_standard_families` | 旧的关联迁移到独立 schema，禁止跨库 FK |
| `paramsturcture_standardfamily` | `param_engine.structure_standard_families` | 同上；旧表拼写错误不沿用 |
| `formula_buyer` | 暂不单独建表 | 若旧实现只用于筛选公式，迁移到规则的上下文条件或宿主查询；待确认业务查询模式 |
| `paramsturcture_buyer` | 暂不单独建表 | 同上 |
| `condition_pool` | `param_engine.condition_pools`（可选） 或由宿主保存 | `check_list_id` 不迁移为外键，改为 `scope_type='checklist'`, `scope_id=<guid>`；`test_points` 单独保留在宿主（当前模块运行输入不需要） |
| `basic_param` | 不直接迁移 | 它是旧查询辅助表，确认无运行时引用后淘汰 |

## 2. 字段映射要点

### `basic_param_rule`
| 旧列 | 新列 | 说明 |
|---|---|---|
| `rule_id` | `id` | 保持原值，便于对照 Trace |
| `param_name` | `param_name` | |
| `priority` | `priority` | 越小优先级越高 |
| `condition_pattern` | `condition_tree_json` | 需转换，见 §3 |
| `default_value` | `actions_json` | 合并进 `AssignAction` 的 `LiteralExpression` 或 `DefaultValue`；旧值字符串按规则类型编码为 JSON 标量 |
| `stop_on_match` | `stop_on_match` | |
| `is_active` | `is_active` | |
| `engine_layer` | `engine_layer` | |
| `param_structure_id` | `structure_id` | 原值引用；若旧数据存在跨库 id，保持字符串 |
| `formula_id` | `formula_id` | |
| — | `condition_schema_version` | 导入后固定为 `1.0`（转换后的表达式树版本） |
| — | `actions_json` | 由 `default_value` + `ConditionPattern.AssignMatches` 转换而来，见 §3 |

## 3. `ConditionPattern` → 表达式树 v1

旧模式顶层本来就是 AND；转换器按以下规则生成 `ConditionNode` 与 `actions_json`：

1. `EqualMatches`：每个 entry → `ComparisonNode(FieldExpression(field), Equal, LiteralExpression(value))`
2. `ComparisonMatches`：每个元素 → `ComparisonNode(FieldExpression(field), op, LiteralExpression(value))`
3. `InMatches`：每个 entry → `InNode(FieldExpression(field), [LiteralExpression(v)...])`
4. `CompositeMatches`：递归转换；`Logic = And/Or/Not` → `AndNode/OrNode/NotNode`
   - 现有 `CompositeCondition` 的 `FieldNames` + `SubConditions` 语义需要按旧实现逐项对齐，不能只按名字猜测；
   - 旧代码文档示例中的 `FieldNames` 没有显式比较值时使用 `IsTruthy`，迁移器必须生成等价条件（如 `Exists + 非 false` 组合），待实现前对照旧实现确认。
5. 产出动作 `actions_json`：
   - 旧 `default_value` 生成一个 `AssignAction { targetParameter = param_name, value = LiteralExpression(default_value) }`；
   - `AssignMatches` 每个元素生成 `AssignAction { targetParameter = param_name, value = FieldExpression(sourceFieldPath), isRequired, defaultValue }`；
   - 若一条规则多个 `AssignMatches`，目标参数名当前只有 `ParamName`，旧实现如何写入多个参数需确认；确认前记录为待确认项，不得猜测。
6. 三值与空值兼容：
   - 旧引擎缺失条件返回 false，新引擎返回 Unknown；对依赖 `Not(缺失)` 变成 true 的旧规则，转换器必须显式生成 `IsMissing/IsNull/IsEmpty` 条件，不能直接交给新三值逻辑。
7. 转换后做一次 round-trip：`old engine(condition) == new evaluator(condition)`，不一致则进入差异清单。

## 4. 迁移脚本建议

- 先创建 `param_engine` schema（`schema-v1.sql`）并建空表；
- 通过一次性导入器（可在模块外脚本或临时 C# Console 项目）读取旧表并转换；
- 导入器输出统计：规则总数、成功转换数、失败/待确认数；
- 不直接在 SQL 内用复杂 JSON 重组 `condition_pattern`，避免不能测试的转换逻辑；
- 导入后发布为 `rule_set_versions` 快照（version 如 `legacy-YYYYMMDD-N`），而不是让运行时直接查询 draft 表。

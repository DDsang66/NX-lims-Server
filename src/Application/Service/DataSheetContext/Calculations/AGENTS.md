# Application/Service/DataSheetContext/Calculations — 数据单自动计算策略

> 本目录是 DataSheet Calculate 的**策略注册与分发层**：一个策略对应一种检测项 / 模板计算模式。

## 1. 目录内容

| 文件 | 职责 |
|---|---|
| `DataSheetCalculationStrategyResolver.cs` | 收集所有 `IDataSheetCalculationStrategy`，按 `CanHandle` 过滤后取 `Priority` 唯一最高者；无命中或同级多命中抛异常 |
| `PassThroughDataSheetCalculationStrategy.cs` | 兜底占位策略（`Priority = int.MinValue`），不修改 docx；新策略优先级更高后自动覆盖 |
| `Dim001CalculationStrategy.cs` | DIM_001 计算策略：优先按 `Template.CalculationMode` 命中，模板未配置时按 `context.TestItemId == "DIM_001"` 兜底；读取 docx → Domain 纯计算 → 写回 |

## 2. 契约

- `IDataSheetCalculationStrategy`：`Mode`、`Priority`、`CanHandle(context, template)`、`CalculateAsync(filePath, context, template, ct)`。
- `IDataSheetCalculationStrategyResolver.Resolve`：无命中或最高优先级并列多命中 → `InvalidOperationException`。
- 模板绑定模式：`Template.CalculationMode`（数据库列 `templates.calculation_mode`，SQL 脚本 `AddTemplateCalculationMode.sql`）。

## 3. 新增计算策略

1. 新建 `XxxCalculationStrategy : IDataSheetCalculationStrategy, IScopedDependency`；
2. 设置唯一 `Mode` 和高于兜底策略的 `Priority`；
3. `CanHandle` 优先匹配模板的 `CalculationMode`，再按 `TestItemId` / 模板信息兜底；
4. 纯公式放 `Domain/Services/DataSheetContext`，docx 读写放 `Infrastructure/TemplateEngine/WordTemplateAdapter`，策略只负责编排；
5. 无需手工注册 DI（Scrutor 扫描 `IScopedDependency`）。

## 4. DIM_001 现行规则

- 缩率 `(After - Original) / Original * 100`，正数伸长、负数收缩；
- 同一行 `Shrinkage` 单独修约；`Average` 用未修约原始值求平均后再修约；
- 修约四舍六入五成双（`MidpointRounding.ToEven`）保留 1 位小数，正数带 `+`；
- 未填写的行跳过，平均值兼容有效行数不固定；
- 写回明细表 Shrinkage/Average 与汇总表 `Sample_result_n`（样本名）、经向/纬向平均值。

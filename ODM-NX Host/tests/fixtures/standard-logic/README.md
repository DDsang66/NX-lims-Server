# 标准逻辑解读 → Core RuleSet JSON 测试夹具

来源：`ODM-NX Host/tests/标准逻辑解读-v1.xlsx`（原架构模式下整理的标准逻辑说明）。

本目录只抽取少量标准做转换验证，**不是全量迁移**，用于验证：
- 旧表格里的“条件/公式/示例”可以表达为 Core AST JSON；
- 通过 Host Authoring/Publication/Provider/Core Runtime 链路执行结果与示例一致。

## 已转换夹具与假设

| 夹具 | 对应工作表 | 覆盖的参数 | 简化/假设 |
|---|---|---|---|
| `aatcc-tm8.v1.json` | AATCC TM8 | RubbingFingerSize / RubbingLoad / RubbingStroke / RubbingClothSize / RubbingTimes / MoistureContent | 全部为固定值规则 |
| `iso-105-x12.v1.json` | ISO 105-X12 | RubbingFingerSize / RubbingClothSize 的条件分支 + 其余固定值 | 按 `SurfaceStates = Raised/Smooth` 分支 |
| `iso-6330.v1.json` | ISO 6330 | MachineType、ReferenceDetergents、ReferenceDetergentsDosage、WashLoad、WashingTemperature、BallastType、WashingCycle、WashProcedure（示例子集） | 1) `Buyer` 使用 `"/"` 表示无指定买家；2) `Other Buyer` 按示例映射 `Type C`；3) 温度沿用表格字符串（如 `"95℃"`）；4) WashProcedure 只转换表格示例中的部分组合；5) 多参数依赖（如 MachineType → 洗涤剂 → 剂量）的单快照测试直接传入中间输入，真实 Host 可通过分层计划表达依赖 |
| `aatcc-tm135.v1.json` | AATCC TM135 | ReferenceDetergents、Dosage、WashLoad、WashProcedure、TestNo、DryingNo、WashingTemperature、BallastType、WashingCycle | 1) `MIld` 统一为 `Mild`；2) BallastType 按表格备注默认 `Type 1`；3) WashProcedure/TestNo 按 4 温度 × 3 过程全量生成 |
| `pilling-cycle-sfl-ngb-10001.v1.dsl` | 实际业务例子（Pilling/ISO 12945，按名称枚举版本） | BuyerCode gate；Woven Package → 2000；其他套餐按纤维名称二级表达式 → Animal 7200 / Plant majority 14400 / Synthetic+ManMade majority 10800 | 1) 动物纤维按“contains”优先于植物/合成多数（对应业务文字“含动物纤维”）；若按图片 majority 语义需改为动物占比 >50 并调整顺序；2) 植物/合成/人造纤维以 `FiberContent` 列表 `{Name, Percent}` 的 `filter/map/sum/any` 二级表达式判定；3) 未知成分/无多数时不产出 PillingCycle，交由需求验收人工裁定；4) Woven/Animal/Plant/Synthetic 规则使用 `stopOnMatch=true` 表达优先级；Mode 默认值不放在规则集，由 TestItem 需求 `UseDefault` 提供 |
| `pilling-cycle-sfl-ngb-10001-category.v1.dsl` | 实际业务例子（Pilling/ISO 12945，按纤维库属性版本） | BuyerCode gate；Woven Package → 2000；其他套餐按 `FiberContent[].Category`（Plant/Animal/Synthetic+ManMade）合计占比最大者判定 → Plant 14400 / Animal 7200 / Synthetic+ManMade 10800 | **推荐版本**：纤维名称不再出现在规则/AST；输入由外部调用方/纤维库归一化为 `{Name, Category, Percent}`，DSL 用 `let` + `filter/map/sum/any` 计算类别合计并比较最大者；平局按规则优先级 Plant > Animal > Synthetic+ManMade 处理（当前 `>=` + `stopOnMatch`）；如需平局转人工裁定可改为严格 `>`；Mode 默认值由 TestItem 需求 `UseDefault` 提供 |

## 说明

- 输入字段（如 `StandardCode`、`MachineType`、`Temperature` 等）由 `EvaluationRequest.Inputs` / Core `Conditions` 传入；
- 规则集 `version` 固定为 `1.0.0`，发布作用域可为 `Standard` + 对应标准编码；
- 旧架构里 `Formula/ParamStructure/ParamRule` 的组合关系尚未做完整迁移；本目录仅做逻辑表达与运行验证样本。

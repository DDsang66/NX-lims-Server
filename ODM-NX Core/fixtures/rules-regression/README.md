# 规则回归基线

该目录用于保存 **迁移前后必须保持一致的规则输入/输出样本**。

## 目录约定

- `sample-ruleset.v1.json`：表达式树 v1 的示例规则集，可直接由 `JsonFileRuleSetProvider` 加载；
- `baseline-output.v1.json`：对应输入条件与期望输出；
- 真实业务语料后续按 `fixtures/rules-regression/real/<domain>/<caseId>.json` 新增，不覆盖已有样本。

## 每次迁移的验收方式

1. 用旧 NX-lims 引擎跑样本，记录 `ParamSet` 与命中规则；
2. 用 ODM-NX Core 新引擎跑同一批样本；
3. 对比参数名、值、顺序和命中规则；
4. 对无法一致的项在 `docs/05-testing-and-migration.md` 的差异清单登记原因，不能静默修改基线。

> 注意：当前样本是架构模板自带的冒烟样本，不代表现有生产规则已全部覆盖。

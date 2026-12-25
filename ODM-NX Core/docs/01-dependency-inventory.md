# 当前 ParamEngine 依赖盘点与迁移去向

本清单对应 NX-lims-Server 现状（`src/`），用于决定每个类在新模块中的归属。原则：

- `ParamEngine.Core`：纯计算、纯模型、零 EF/NX-lims/OpenXml/日志框架依赖；
- `ParamEngine.Application`：用例编排、端口使用，不直接访问 DbContext；
- `ParamEngine.Infrastructure`：EF Core、JSON/文件、数据库适配器；
- 宿主 Adapter：把 NX-lims/ODM 聚合转换为模块 Request，写回结果。

## 1. 现有文件去向

### 1.1 纯规则/条件/公式核心（→ Core）

| 现有位置 | 说明 / 当前外部耦合 | 新去向 |
|---|---|---|
| `src/Domain/Aggregeates/ParamEngineContext/ParamRuleContext/ParamRule.cs` | 聚合根；引用了 `DocumentFormat.OpenXml`、`Microsoft.Extensions.FileSystemGlobbing` 等无关 using；依赖 `NX-lims AggregateRoot` | Core `Rules/RuleDefinition`；保留业务校验但去掉宿主基类和无关 using |
| `.../ParamRuleContext/ValueObj/ConditionPattern.cs` | 顶层 AND 的固定分桶结构 | 由 **ConditionNode AST** 替代；保留旧 DTO 仅用于迁移转换器 |
| `.../ValueObj/CompositeCondition.cs` | AND/OR/NOT 嵌套，依赖字段引用与子条件 | Core AST 的 `AndNode/OrNode/NotNode` |
| `.../ValueObj/ComparisonCondition.cs` | 比较条件 | Core `ComparisonNode` + 操作符 |
| `.../ValueObj/AssignMatch.cs` | 从条件池取值赋给结果 | Core `AssignAction` + `ValueExpression`（Transformer 用 `FunctionExpression` 表达） |
| `.../ValueObj/ParamValue.cs` | 结果值包装 | Core 结果值模型或保持 JSON 标量 |
| `.../ValueObj/ParamRuleId.cs` | 宿主值对象基类 | Core 内部简单 Id（若需要）或字符串 RuleId |
| `.../FormulaContext/Formula.cs` | 公式定义；依赖宿主值对象 | Core/Definitions `FormulaDefinition`（外部 id 作为字符串） |
| `.../ParamStructureContext/ParamStructure.cs` | 参数结构；依赖宿主状态/值对象 | Core/Definitions `ParamStructureDefinition` |
| `.../ParamStructureContext/ValueObj/ParamSchema.cs` | 参数 Schema | Core/Definitions，JSON 序列化 |
| `.../ValueObj/ParamDefinition.cs` | 参数定义 | Core/Definitions |
| `.../ValueObj/ParamLimitation.cs` | 限制模型 | Core/Definitions |
| `.../ValueObj/ConditionRequirement.cs` | 条件需求 | 待确认：Core 或 Application |
| `.../StandardFamilyContext/StandardFamily.cs` | 标准族定义 | Core/Definitions 或宿主提供映射；不能依赖 NX-lims Standard 聚合 |
| `src/Domain/Services/ConditionPatternBuilder.cs` | 构造旧模式；依赖 `IMatchExpression` 等接口 | Core 规则构建/编译器；输出 ConditionNode |
| `src/Domain/Services/ValueComparer.cs` | 值比较；当前有字符串/数值转换逻辑 | Core `ValueCoercion` / `ConditionEvaluator` |
| `src/Domain/Services/Parser.cs` | 自然语言/表达式解析；依赖 Infrastructure 的 tokenizer/serializer | Core 解析器（去掉 Infrastructure 接口依赖，改为 Core 自身 token/AST） |
| `src/Domain/Services/Tokenizer.cs` | 文本分词；同上 | Core Tokenizer |
| `src/Domain/Services/ParamGenerationEngine.cs` | 顺序执行规则；依赖 `ILogger`、ConditionPool 聚合 | Core 纯规则评估器（或 Application 编排）；不依赖日志/宿主聚合 |
| `src/Domain/Services/ParamEngineScheduler.cs` | 收集并调度规则；`testItemId` 目前未充分利用，依赖大量仓储 | Application/Infrastructure 编排；拆成用例 + 规则集加载 |
| `src/Domain/Services/Compensation/ParamCompensationService.cs` | 补全参数；直接依赖 `Infrastructure.Service.ConvertToTypedValueService` | Core 或 Application 的纯补全策略；类型转换下沉 Core `ValueCoercion` |
| `src/Domain/Services/ConditionPoolContext/ConditionAccessor.cs` | 条件池字段访问 | Core `ConditionContext` |
| `.../ConditionPoolContext/ConditionEnricher.cs` | 条件补全 | Application/规则集预处理；禁止返回 null + Console.WriteLine 的临时实现 |
| `.../ConditionPoolContext/ConditionPoolComparisonService.cs` | 条件池比较 | Core/Application 复用同一比较语义 |
| `.../ConditionPoolContext/GenerateRequiredConditionsService.cs` | 生成必填条件 | 待确认：规则驱动或宿主业务流程；如纯规则计算则移入 Application |
| `src/Domain/Services/Validate/*`（ParamRuleValidateService 等） | 参数/结构/公式/规则校验 | Core 定义校验 + Application 用例校验；去掉宿主状态依赖 |

### 1.2 模型/边界需重新设计

| 现有位置 | 问题 | 处理 |
|---|---|---|
| `.../ConditionPoolContext/ConditionPool.cs` | 含 `CheckListId`、`TestPoints`、宿主状态枚举 | 不进入 Core；改为 `ParamEvaluationRequest.Conditions`。模块可选持久化 `condition_pools` 只保存 `scope_type/scope_id` |
| `.../Enums/ConditionPoolStatus.cs` | 宿主流程状态 | 留在宿主或可选的 `condition_pools.status` |
| `.../Enums/ComparisonOperator.cs`、`LogicalOperator.cs` | 与 AST 操作符重复 | 合并进 Core 枚举，保留旧枚举用于导入映射 |
| `.../FormulaContext/Enums/SlotType.cs` | 公式槽位类型 | Core FormulaDefinition 中保留为值对象/枚举 |
| `src/Domain/Contract/Service/Engine/**` | 领域接口大量暴露宿主类型 | 由 Core Ports 替代；`IParamGenerationEngine` 等先作为旧接口适配器，验证后删除 |

### 1.3 Application 用例与适配器

| 现有位置 | 当前职责 | 新去向 |
|---|---|---|
| `src/Application/Service/ParamGenerateService/ParamGenerationCoordinator.cs` | 直接使用多个 Repository | Application 编排；Repository 改为 Core Ports + Infrastructure 实现 |
| `.../ParamGenerationUseCaseService.cs` | 直接读 CheckList/CheckListItem/TestItem 等宿主聚合 | 宿主 Adapter；只向模块传 Request |
| `src/Application/Service/ParamRuleAppService/ParamRuleApplicationService.cs` | 规则 CRUD + 激活/校验 | Application 规则管理用例；去除 Mapster/DTO 对外暴露 |
| `.../ParamRuleQueryService.cs` | 查询 | Application 查询用例 |
| `.../RuleTranslationService.cs` | 规则文本翻译/解析 | 移入 Core 解析能力或 Application；统一输出 ConditionNode |
| `src/Application/Service/ParamStructureContext/*` | 结构 CRUD/查询 | Application 定义管理用例 |
| `src/Application/Service/FormulaContext/*` | 公式 CRUD/查询；`DeleteFormulaAsync` 当前只返回成功未删除 | Application 用例；修复或明确软删语义 |
| `src/Application/Service/ConditionPoolContext/*` | 条件池生成/管理，依赖 CheckList/Order/TestItem | 留在宿主或拆出纯“条件需求/补全”逻辑 |
| `src/Domain/Contract/Repository/ParamEngineContext/**` | 宿主仓储接口 | Infrastructure 内部接口；不再暴露给 Core |
| `src/Infrastructure/Data/Repository/{ParamRule,ParamStructure,Formula,ConditionPool,StandardFamily}Repository.cs` | EF 仓储 | 新模块 Infrastructure，使用 `ParamEngineDbContext` |

### 1.4 运行入口 / DTO

| 现有位置 | 处理 |
|---|---|
| `src/Application/Contract/DTOs/{ParamRuleContext,ParamStructureContext,ParamFormulaContext,ConditionPoolContext}/**` | 宿主 DTO；新模块用 Core `ParamEvaluationRequest/Result`；CRUD DTO 放 Application.Contracts |
| `src/Web API/**` 的 ParamRules/ParamStructure/ParamFormula/ConditionPool controllers | 宿主 API 适配层；可保留调用新模块 Application |
| `src/Application/Service/CheckListContext/CheckListAppService.cs`、`ReviewController` 中调用 ParamEngine 的位置 | 改为调用宿主 Adapter → `IParamEngineRuntime` |

## 2. 依赖红线

禁止在 `ParamEngine.Core` / `ParamEngine.Application` 出现：

- `Microsoft.EntityFrameworkCore*`
- `Microsoft.Extensions.Logging`（Core 使用 `IParamEngineTelemetry`）
- `DocumentFormat.OpenXml` / `ClosedXML` / EPPlus / Office Interop
- `Mapster` / ASP.NET Core MVC
- `NX-lims` 命名空间（`CheckList`、`TestItem`、`Buyer`、`Order`、`Standard` 聚合等）
- 对 `DbContext`、Repository、`IUnitOfWork` 的直接引用

建议在后续测试项目加入架构测试：扫描程序集引用/命名空间，违反即失败。

## 3. 待确认清单（迁移前）

1. `CompositeCondition` 的 `FieldNames` 在无显式比较时是 truthy 判断还是字段引用？迁移器必须与旧实现一致。
2. `AssignMatches` 多赋值时旧实现的写入目标参数名规则。
3. `EngineLayer` 的完整枚举含义及调度优先级是否仅靠 `Priority`。
4. `StopOnMatch` 是否保持全局停止，还是应改为按参数名停止（新模型可在规则集版本中切换，但必须是大版本行为变更）。
5. `FormulaAppService.DeleteFormulaAsync` 的未删除行为是否产品预期。
6. 现有 `ConditionPool` 的 `Status` / `TestPoints` 是否参与运行规则；如有，应作为 Request 输入还是筛选规则集的上下文。

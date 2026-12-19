using NX_lims_Softlines_Command_System.Domain.Model.Entities;
using NX_lims_Softlines_Command_System.Domain.Share.Interface;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.FiberContext.IngredientAnalysis.Enums;
using NX_lims_Softlines_Command_System.src.Domain.Aggregeates.FiberContext.IngredientAnalysis.ValueObj;
using NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Domain.Aggregeates.FiberContext.IngredientAnalysis
{
    public sealed class IngredientAnalysisCalculation
    {
        private List<FiberComponent> _components = new();
        public long Id { get; private set; } /*AnalysisId*/
        public string ReportNo { get; private set; } = string.Empty;//报告流水号
        public string Buyer { get; private set; } = string.Empty;//买家
        public List<string> Methods { get; private set; } = new();

        /// <summary>
        /// **只算一份**时用的那个标准 = <see cref="Methods"/> 的第一个。
        ///
        /// **它的含义比"本次采用的标准"窄**：多标准记录由 <see cref="CalculatePerStandard"/> 按
        /// <see cref="StandardsToRender"/> 逐份计算。这个属性只服务"只出一份"的场合 ——
        /// <see cref="Calculate"/> 的默认路径、<see cref="Result"/>（= 第 1 份），
        /// 以及 CalculateAsync / CalculateByReportAsync 两条重算路径。
        ///
        /// 仍然**只在这一处推导**：Methods.FirstOrDefault() ?? string.Empty 全类仅此一份。
        /// 服务层不用它去查回潮率列 —— 回潮率是**按各自的标准**逐个查的。
        /// </summary>
        public string SelectedStandard => Methods.FirstOrDefault() ?? string.Empty;

        /// <summary>Methods 为空时的退化形态，复用同一个实例，避免每次访问都分配。</summary>
        private static readonly IReadOnlyList<string> EmptyStandard = new[] { string.Empty };

        /// <summary>
        /// 本次要出几份、各按哪个标准。
        ///
        /// <see cref="Methods"/> 非空时就是它本身 —— **顺序 = 前端勾选顺序，刻意保留**
        /// （勾选顺序是分析员的显式选择，不做规范化）。
        ///
        /// 为空时**退化成单个空标准**，而不是空列表：今天"method 为空的记录仍会去查一次 Iso 回潮率列"
        /// 这个行为要保住，空列表会把整条路径短路掉，那是回归。
        /// </summary>
        public IReadOnlyList<string> StandardsToRender =>
            Methods.Count > 0 ? Methods : EmptyStandard;

        /// <summary>
        /// 每个标准各算一份的结果，顺序与 <see cref="StandardsToRender"/> 一致。
        ///
        /// 只由 <see cref="CalculatePerStandard"/> 填充。<see cref="Calculate"/>（单份路径）
        /// **不碰它** —— 单标准记录走的仍是原来那条只算一份的代码路径。
        /// </summary>
        public IReadOnlyList<AnalysisResult> StandardResults { get; private set; }
            = Array.Empty<AnalysisResult>();

        public IReadOnlyList<FiberComponent> Components => _components.AsReadOnly();
        public RemarkLabel RemarkGroup { get; private set; } = new();
        public AnalysisType Type { get; private set; } // 枚举：单组分/多组分
        public AnalysisResult Result { get; private set; } = AnalysisResult.Empty();//字典映射
        private IReadOnlyDictionary<string, decimal> _moistureRegainMap = new Dictionary<string, decimal>();

        /// <summary>
        /// 纤维英文名 → 中文名。**与标准无关**，一份实例的各段共用同一张表。
        /// 表本身的取舍（读哪张库表、空值怎么丢）见 <c>IFiberDatabaseRepository.GetChineseNameMapAsync</c>。
        /// </summary>
        private IReadOnlyDictionary<string, string> _fiberChineseNames = EmptyChineseNames;

        private static readonly IReadOnlyDictionary<string, string> EmptyChineseNames
            = new Dictionary<string, string>();

        /// <summary>
        /// 实体创建工厂方法，包含领域验证逻辑
        /// </summary>
        /// <param name="id"></param>
        /// <param name="reportNo"></param>
        /// <param name="buyer"></param>
        /// <param name="methods"></param>
        /// <param name="type"></param>
        /// <param name="components"></param>
        /// <returns></returns>
        /// <exception cref="DomainException"></exception>
        public static IngredientAnalysisCalculation Create(
                long id,
                string reportNo,
                string buyer,
                List<string> methods,
                AnalysisType type,
                List<FiberComponent> components,
                RemarkLabel? remarkLabel = null)
        {
            // 领域验证
            if (id <= 0) throw new ArgumentException("Id is required");
            if (string.IsNullOrWhiteSpace(reportNo)) throw new ArgumentException("RepoNo. is required");
            if (methods == null || !methods.Any()) throw new ArgumentException("Methods are required");
            if (components == null || !components.Any()) throw new ArgumentException("至少包含一组分数据");
            

            return new IngredientAnalysisCalculation
            {
                Id = id,
                ReportNo = reportNo,
                Buyer = buyer,
                Methods = methods,
                Type = type,
                _components = components ?? new List<FiberComponent>(),
                RemarkGroup = remarkLabel ?? new RemarkLabel()
            };
        }

        /*------------------------------------------计算逻辑------------------------------------------------------------------------------*/

        /// <summary>
        /// 只算一份（= <see cref="SelectedStandard"/> 那一份）。
        /// </summary>
        /// <remarks>
        /// 正文抽到 <see cref="CalculateForStandard"/> 之后，这里只剩一行委托。
        /// **签名与行为逐字不变** —— 服务层两条重算路径与既有契约测试原样通过。
        /// </remarks>
        public AnalysisResult Calculate(
            IReadOnlyDictionary<string, decimal>? moistureRegainMap = null,
            IReadOnlyDictionary<string, string>? fiberChineseNames = null)
        {
            // 模式**恒为常规**：这条路径没有模式来源（调用它的是按记录重算那两条，
            // 库里不存模式）。要看 2C 就传 Methods 只有一项、走 CalculatePerStandard。
            Result = CalculateForStandard(SelectedStandard, moistureRegainMap, fiberChineseNames, StandardMode.Current);
            return Result;
        }

        /// <summary>
        /// 逐标准各算一份。顺序 = <see cref="StandardsToRender"/>，每个标准取**它自己的**回潮率 map。
        /// </summary>
        /// <param name="mrByStandard">标准串 → 该标准的回潮率 map。</param>
        /// <param name="mode">
        /// 标准取值口径（常规 / 2C），<b>整份共用同一个</b> —— 一份报告不会一半常规一半 2C。
        /// 缺省常规，故既有调用点原样通过。
        /// </param>
        /// <remarks>
        /// 结果写进 <see cref="StandardResults"/>，<see cref="Result"/> 取第 1 份 ——
        /// 两条重算路径读的就是 <see cref="Result"/>，所以它们**只回第 1 个标准**
        /// （这两条路径不产 docx、没有可合并的产物，故不去补第 2..N 份）。
        /// **不做去重**：同一记录里两个完全相同的标准串会各出一份。前端 el-select multiple
        /// 不允许选重复值，生产走不到，不为它发明规则。
        /// 某标准在 <paramref name="mrByStandard"/> 里查不到时按**空 map** 算（回潮率 0），
        /// 与 <see cref="Calculate"/> 的既有默认值同口径。服务层是按 <see cref="StandardsToRender"/>
        /// 逐个查的，正常不会缺项。
        /// </remarks>
        public IReadOnlyList<AnalysisResult> CalculatePerStandard(
            IReadOnlyDictionary<string, IReadOnlyDictionary<string, decimal>> mrByStandard,
            IReadOnlyDictionary<string, string>? fiberChineseNames = null,
            StandardMode mode = StandardMode.Current)
        {
            var list = StandardsToRender
                .Select(std => CalculateForStandard(
                    std,
                    mrByStandard != null && mrByStandard.TryGetValue(std, out var m) ? m : null,
                    fiberChineseNames,
                    mode))
                .ToList();

            StandardResults = list;
            Result = list[0];
            return list;
        }

        /// <summary>
        /// 单个标准的计算正文 —— 从 <see cref="Calculate"/> 原样抽出的那一段。
        /// </summary>
        /// <remarks>
        /// **与抽出前的唯一差别**：方法链那一处把 <see cref="SelectedStandard"/> 换成了入参
        /// <paramref name="standard"/>，且不再写 <see cref="Result"/>（由调用方决定写不写）。其余逐字未动。
        /// </remarks>
        /// <param name="mode">
        /// 取值口径，**只喂给方法链那一处**（<see cref="SelectedStandard"/> 的取值、
        /// 回潮率查表、中文化闸门、标签生成都与它无关）。走**参数**而不是私有字段：
        /// 本类里没有第二处读它，存成字段就是纯冗余状态。
        /// </param>
        private AnalysisResult CalculateForStandard(
            string standard,
            IReadOnlyDictionary<string, decimal>? moistureRegainMap,
            IReadOnlyDictionary<string, string>? fiberChineseNames,
            StandardMode mode)
        {
            _moistureRegainMap = moistureRegainMap ?? new Dictionary<string, decimal>();
            _fiberChineseNames = fiberChineseNames ?? EmptyChineseNames;

            // 1) 基础参数
            var result = AnalysisResult.Empty()
                .WithBasicParams(ReportNo, Buyer, DateTime.Now, Methods)
                .WithComponentType(Type);

            // 2) 根据分析类型执行对应计算策略
            var calculatedFiberResult = Type switch
            {
                AnalysisType.Single => CalculateSingleComponents(
                    Components.OfType<SingleFiberComponent>()),

                AnalysisType.Multiple => CalculateMultipleComponents(
                    Components.OfType<DissolvedFiberComponent>(),
                    Components.OfType<SplittingFiberComponent>()),

                _ => throw new NotSupportedException($"不支持的成分分析类型: {Type}")
            };

            //计算calculatedFiberResult中每个成分列Rate
            calculatedFiberResult = CalculateRates(calculatedFiberResult);

            // 2.5) 父槽下插展示子行（纤维素父槽、复合纤维父行，各一遍、互斥）。
            // **必须排在 CalculateRates 之后**：这时父行 Rate 已是最终值，子行按占比切它一份；
            // 子行没有称量值、也不参加上面那趟分母，所以父行与所有既有行的数一个都不动。
            // 哪些表要它、哪些表要跳过它，由展示层（适配器）与下面几处消费者各自判 IsDisplaySubRow。
            calculatedFiberResult = AppendCellulosicSubRows(calculatedFiberResult);
            calculatedFiberResult = AppendBicomponentSubRows(calculatedFiberResult);

            // 3) 计算实际成分数（多组分需要统计 FiberRows 中的成分行）
            //    下插的展示子行不算成分 —— 它们只是父行那 100% 的拆法。
            var actualComponentCount = Type == AnalysisType.Multiple
                ? calculatedFiberResult
                    .OfType<MultiCalculatedFiberItem>()
                    .SelectMany(m => m.MultiFiberRowUnits ?? new List<MultiFiberRowUnit>())
                    .Count(r => !r.IsDisplaySubRow && r.Section == "/" && !string.IsNullOrWhiteSpace(r.Sum))
                : calculatedFiberResult.Count;

            result = result.WithAnalysisItems(calculatedFiberResult, actualComponentCount);

            // 3.5) 设备选型（对应 Excel L23/O23/R23/L24/O24）
            // 闸门是**分析类型**，不是纤维条数 —— 见 SelectEquipment 的说明。
            // 显微镜**只有一台**，父槽记录与普通记录同口径：原先"含 cellulosic 父槽就追加。
            var orderedFiberNames = GetOrderedFiberNames();
            var equipment = SelectEquipment(Type, orderedFiberNames);
            result = result.WithEquipment(equipment);

            // 3.6) 自动拼接 Methods（对应 Excel L4 公式）
            // 配对另走**槽位通道**（第三条通道），GetOrderedFiberNames() 一字不动 —— 它继续喂
            // 上面的设备选型、上面的显微镜追加、以及规则表里的三处 `*cellulosic fibre` 字面量判定。
            // 三条通道职责不同，不合并：扁平列表管"报告上印什么"，槽位管"拿哪些名字去查表"。
            //
            // `Type == Single` 是**整条链的分流开关**：单组分走
            // BuildSingleComponentChain —— 一律不派生定量子标准，只出勾选的标准本身 + 鉴别法；
            // ISO / DIN / EN / BS 四族另补第 1 部分（通则）。详见 BuildMethodString 的说明。
            // ⚠️ **不能**按纤维条数代传。
            // `mode` 是**第四个**维度（族 × 模式），只换分部印哪个版本，不换链路形状。
            //
            // 要不要补第 1 部分（通则） → ISO/DIN/EN/BS 四族在鉴别法之后补一段。
            // 触发两条：**拆分列**里有成分（手工分离只写在 1833-1 的 Annex B 里），
            // 或「溶解 1 / 溶解 2」**两段都用上**（两个及以上非空的溶解组）。
            // 空行前端会提交、适配器已滤掉，这里再判一次空白，手工构造 Components 的测试也不会误判。
            //
            // ⚠️ 溶解侧只能按 `DissolutionUnits` 是否非空来数：适配器对 fiberDissolvedList 的
            // **每个条目**都建一个 DissolvedFiberComponent，空组也建（两条空组 = 2，会误判）。
            var needsGeneralPart = Components.OfType<SplittingFiberComponent>()
                    .Any(c => !string.IsNullOrWhiteSpace(c.FiberName))
                || Components.OfType<DissolvedFiberComponent>()
                    .Count(c => c.DissolutionUnits.Any(u => !string.IsNullOrWhiteSpace(u.FiberName))) >= 2;
            // 定量分部（配对 / 三元分支）只认**溶解段**：拆分列的成分不参与配对
            // （见 GetDissolvedFiberSlots 与 BuildMethodString 的说明）。
            // JIS 链派生另需要：拆分列 / 溶解列各自有没有成分（2 组分时 -2-2 / -2-3 据此取舍）。
            var hasSplitting = Components.OfType<SplittingFiberComponent>()
                .Any(c => !string.IsNullOrWhiteSpace(c.FiberName));
            var hasDissolved = Components.OfType<DissolvedFiberComponent>()
                .Any(c => c.DissolutionUnits.Any(u => !string.IsNullOrWhiteSpace(u.FiberName)));
            var methodString = FiberStandardChainBuilder.BuildMethodString(
                standard, orderedFiberNames, GetOrderedFiberSlots(), Type == AnalysisType.Single, mode,
                needsGeneralPart, GetDissolvedFiberSlots(), hasSplitting, hasDissolved);
            result = result.WithMethods(methodString);

            // 3.6.1) 国标中文化 —— **按段**判定，读的是本份的标准（与上面那条同源）。
            // 闸门只有这一个出处：报告侧的五个标签、Test Result/Recommendation 的纤维名、
            // 页脚 MR 汇总，全都从 UseChineseNames 这一个布尔分流，不各判各的。
            result = result.WithChineseNames(_fiberChineseNames, FiberChineseName.IsChineseReport(standard));

            // 3.7) 燃烧法 —— 取 ISO/TR 11827:2012 表 A.1 的**气味列**（一纤维一行），
            // 不是标准里不存在的 Paper / Feather / Black Smoke 三桶（那是 burn-test 速记法）。
            // 名单与上面的 orderedFiberNames 同源同序，只对复组分行下钻到组分子纤维。
            result = result.WithBurningTest(GetOrderedFiberNamesForBurning());

            // 4) 计算标签/备注
            var calculatedRemarkResult = GenerateRecommendedLabel(RemarkGroup, calculatedFiberResult, standard);

            result = result.WithRemarkLabelResult(calculatedRemarkResult);

            // 5) 不再写 Result —— 由调用方决定（Calculate 写、CalculatePerStandard 取第 1 份写）。
            return result;
        }

        /// <summary>
        /// 单组分计算
        /// </summary>
        /// <param name="singles"></param>
        /// <returns></returns>
        private List<CalculatedFiberResult> CalculateSingleComponents(IEnumerable<SingleFiberComponent> singles)
        {
            var qualitative = GetFiberQualitative();

            return singles.Select(component => new SingleCalculatedFiberItem
            {
                Qualitative = qualitative,
                Reagent = ReagentCalculateMethod(qualitative),
                FiberName = component.FiberName,
                Sample = component.Sample,
                Rate = 100m    // 单组分固定为100%
            }).Cast<CalculatedFiberResult>().ToList();
        }

        /// <summary>
        /// 多组分计算
        /// </summary>
        /// <param name="dissolveds"></param>
        /// <param name="splittings"></param>
        /// <returns></returns>
        private List<CalculatedFiberResult> CalculateMultipleComponents(IEnumerable<DissolvedFiberComponent> dissolveds, IEnumerable<SplittingFiberComponent> splittings)
        {
            // 1) 计算样品总干重（所有拆分列 + 所有溶解列的原始干重）
            //    每个溶解组独立 fallback：若 OriginalGSM 未填，取该组第一溶解行 GSM ——
            //    首行是复合纤维父行时取**父行总重**（父行没填才按子行取，见 DissolvedGroupStartGsm）。
            var dissolvedT1 = dissolveds.Sum(d => DissolvedGroupStartGsm(d).Trail1);
            var dissolvedT2 = dissolveds.Sum(d => DissolvedGroupStartGsm(d).Trail2);
            var totalGSMTrail1 = splittings.Sum(s => (decimal)s.GSMTrail1) + dissolvedT1;
            var totalGSMTrail2 = splittings.Sum(s => (decimal)s.GSMTrail2) + dissolvedT2;

            var splittingUnits = CalculateSplittingUnits(splittings, totalGSMTrail1, totalGSMTrail2);

            // 计算溶解列的起始 Yarn 下标（承接拆分列的最后一个）
            // 拆分列每个组件对应一个 DissolutionUnit，所以数量 = 最后一个 Yarn # 编号
            var startYarnIndex = splittingUnits.Count;

            // 计算溶解列的单元
            var dissolvedUnits = CalculateDissolvedUnits(dissolveds, totalGSMTrail1, totalGSMTrail2, startYarnIndex);

            // 合并所有单元（拆分列 + 溶解列）
            var allUnits = splittingUnits.Concat(dissolvedUnits).ToList();

            var qualitative = GetFiberQualitative();

            // 只创建一个 MultiCalculatedFiberItem 包含所有单元，避免每个溶解组重复复制 allUnits 导致百分比被重复计算
            var item = new MultiCalculatedFiberItem
            {
                Qualitative = qualitative,
                Reagent = ReagentCalculateMethod(qualitative),
                GSMTrail1 = totalGSMTrail1,
                GSMTrail2 = totalGSMTrail2,
                MultiFiberRowUnits = allUnits,
                Sample = dissolveds.FirstOrDefault()?.Sample ?? string.Empty
            };
            return new List<CalculatedFiberResult> { item };
        }

        /// <summary>
        /// 拆分列单元结果
        /// </summary>
        /// <param name="splittings"></param>
        /// <param name="totalGSMTrail1"></param>
        /// <param name="totalGSMTrail2"></param>
        /// <returns></returns>
        private List<MultiFiberRowUnit> CalculateSplittingUnits(IEnumerable<SplittingFiberComponent> splittings, decimal totalGSMTrail1, decimal totalGSMTrail2)
        {
            var units = new List<MultiFiberRowUnit>();
            int yarnIndex = 1;

            foreach (var s in splittings.OrderBy(x => x.SplittingOrder))
            {
                // 双组分父行的总重取**父行自己的称量值**。
                // 原先取的是子行一（"父 GSM 取子行第一个的数据"），于是"父重 = 两子之和"那
                // 11 条记录的父行被算成了其中一份，外层百分比偏小。见 ResolveBicomponentParentGsm。
                var (actualGsm1, actualGsm2) = ResolveBicomponentParentGsm(
                    s.GSMTrail1, s.GSMTrail2, s.BicomponentSubFibers);

                var rateTrail1 = totalGSMTrail1 == 0 ? 0 : actualGsm1 / totalGSMTrail1 * 100;
                var rateTrail2 = totalGSMTrail2 == 0 ? 0 : actualGsm2 / totalGSMTrail2 * 100;
                var avg = (rateTrail1 + rateTrail2) / TrialDivisor(actualGsm1, actualGsm2);

                units.Add(new MultiFiberRowUnit
                {
                    Section = $"{{Yarn #{yarnIndex}}}",
                    Sum = s.FiberName,
                    GSMTrail1 = actualGsm1,
                    GSMTrail2 = actualGsm2,
                    RateTrail1 = rateTrail1,
                    RateTrail2 = rateTrail2,
                    Avg = avg,
                    Correct = 1,
                    // 拆分行恒 d=1，没有可扣的增量；把字段补齐只是让公式不必分叉。
                    DeductedAvg = avg,
                    MoistureRegain = 0,
                    Rate = 0,
                    CellulosicSubFibers = s.CellulosicSubFibers ?? new(),
                    BicomponentSubFibers = s.BicomponentSubFibers ?? new()
                });

                yarnIndex++;
            }

            return units;
        }

        /// <summary>
        /// 计算溶解列的单元结果
        /// 规则：
        /// 1. 每个溶解组共享相同的 Section 下标
        /// 2. 第1行为起始行：Sum=所有成分缩写拼接，Rate=OriginalGSMTrail/total
        /// 3. 中间行（非最后成分）：Rate=(当前成分重量-下一成分重量)/total（差值=被溶解掉的量）
        /// 4. 最后一行：Rate=当前成分重量/total（剩余的就是它自己）
        /// </summary>
        private List<MultiFiberRowUnit> CalculateDissolvedUnits(IEnumerable<DissolvedFiberComponent> dissolveds,decimal totalGSMTrail1,decimal totalGSMTrail2,int startIndex)
        {
            var units = new List<MultiFiberRowUnit>();

            int currentIndex = startIndex;

            foreach (var group in dissolveds)
            {
                currentIndex++;

                var section = $"{{Yarn #{currentIndex}}}";

                var groupUnits = group.DissolutionUnits.OrderBy(u => u.DissolutionStep).ToList();
                if (groupUnits.Count == 0) continue;  // 跳过空溶解组

                int componentCount = groupUnits.Count;

                // 起始行 GSM：有 originalGSM 则用它，否则用第一条 dissolved row 的 GSM
                //（首行是复合纤维父行时取父行总重：父行没填才按子行取，与总量那一处同源）
                var startGsm = DissolvedGroupStartGsm(group);
                var startGsm1 = startGsm.Trail1;
                var startGsm2 = startGsm.Trail2;

                // 计算所有成分缩写拼接
                var abbreviations = groupUnits.Select(u => GetFiberAbbreviation(u.FiberName)) .ToList();

                var combinedAbbreviation = string.Join("/", abbreviations);

                // 第1行：起始行（所有成分缩写拼接）— 多组分才需要（单组分缩写不含'/'会被误判为成分）
                if (componentCount > 1)
                {
                    units.Add(new MultiFiberRowUnit
                    {
                        Section = section,
                        Sum = combinedAbbreviation,
                        GSMTrail1 = startGsm1,
                        GSMTrail2 = startGsm2,
                        RateTrail1 = SafeDivide(startGsm1, totalGSMTrail1),
                        RateTrail2 = SafeDivide(startGsm2, totalGSMTrail2),
                        Avg = (SafeDivide(startGsm1, totalGSMTrail1) + SafeDivide(startGsm2, totalGSMTrail2))
                              / TrialDivisor(startGsm1, startGsm2),
                        // 组头行不是纤维，没有损伤系数 —— 与下面 MoistureRegain 留空同源，
                        // 适配器据此印空白。原工作簿的组头行也没有 Correct 这一格。
                        // 该行被 allComponentRows 的两道 Where 挡在 Rate 分母外，故这里填 0 不动任何算术。
                        Correct = 0,
                        MoistureRegain = 0,
                        Rate = 0
                    });
                }

                // 组内成分行分两趟：先算每行的 Avg 与 d，再按下一个成员的 d 扣增量 ——
                // U_i = Avg_i·d_i − Avg_{i+1}·(d_{i+1} − 1)，末位不扣。组内合计因此恒 100%
                // （GB/T 2910.1 / ISO 1833-1 的 P₂ = 100 − P₁）。见 FiberDamageFactor 的类注释。
                var rows = new List<MultiFiberRowUnit>(componentCount);

                for (int i = 0; i < componentCount; i++)
                {
                    var current = groupUnits[i];
                    var isLast = i == componentCount - 1;

                    decimal ownGsm1, ownGsm2, curGsm1, curGsm2;
                    // 同 CalculateSplittingUnits —— 双组分父行取父行自己的称量值。
                    (curGsm1, curGsm2) = ResolveBicomponentParentGsm(
                        current.GSMTrail1, current.GSMTrail2, current.BicomponentSubFibers);

                    // own = 当前行 - 下一行（差值 = 被溶解掉的量）
                    // 最后一行 own = 当前行自身
                    decimal nextGsm1 = !isLast ? (decimal)groupUnits[i + 1].GSMTrail1 : 0m;
                    ownGsm1 = curGsm1 - nextGsm1;
                    decimal nextGsm2 = !isLast ? (decimal)groupUnits[i + 1].GSMTrail2 : 0m;
                    ownGsm2 = curGsm2 - nextGsm2;

                    // rate = (own / firstRowGsm) * (startGsm / total) * 100
                    // 首行是复合纤维父行时取父行总重（裸值常常是 0，父行没填才按子行取，见 DissolvedGroupStartGsm）。
                    var firstRow = ResolveBicomponentParentGsm(
                        groupUnits[0].GSMTrail1, groupUnits[0].GSMTrail2,
                        groupUnits[0].BicomponentSubFibers);
                    var firstRowGsm1 = firstRow.Trail1;
                    var firstRowGsm2 = firstRow.Trail2;
                    var rateTrail1 = totalGSMTrail1 == 0 || firstRowGsm1 == 0
                        ? 0m : ownGsm1 / firstRowGsm1 * (startGsm1 / totalGSMTrail1) * 100m;
                    var rateTrail2 = totalGSMTrail2 == 0 || firstRowGsm2 == 0
                        ? 0m : ownGsm2 / firstRowGsm2 * (startGsm2 / totalGSMTrail2) * 100m;

                    rows.Add(new MultiFiberRowUnit
                    {
                        Section = section,
                        Sum = current.FiberName,
                        GSMTrail1 = curGsm1,
                        GSMTrail2 = curGsm2,
                        RateTrail1 = rateTrail1,
                        RateTrail2 = rateTrail2,
                        Avg = (rateTrail1 + rateTrail2) / TrialDivisor(curGsm1, curGsm2),
                        // 损伤系数挂在"前一个成分被溶掉、本行是残留"这一对上，所以组内第一个成员恒 1。
                        // 本行是分组父槽时 d 要按它下面录的子纤维取，故把子纤维一并传进去。
                        // 见 FiberDamageFactor 的类注释。
                        Correct = i == 0 ? 1m : FiberDamageFactor.Resolve(
                            groupUnits[i - 1].FiberName, current.FiberName, current.CellulosicSubFibers),
                        MoistureRegain = 0,
                        Rate = 0,
                        CellulosicSubFibers = current.CellulosicSubFibers ?? new(),
                        BicomponentSubFibers = current.BicomponentSubFibers ?? new()
                    });
                }

                for (int i = 0; i < rows.Count; i++)
                {
                    var deducted = rows[i].Avg * rows[i].Correct;

                    // 本组**下一个**成员被 d 放大出来的那部分，从本行扣掉；末位没有下一个，不扣。
                    // 扣减不跨组 —— 这里只在同一 groupUnits 内成对。
                    if (i + 1 < rows.Count)
                        deducted -= rows[i + 1].Avg * (rows[i + 1].Correct - 1m);

                    rows[i] = rows[i] with { DeductedAvg = deducted };
                }

                units.AddRange(rows);
            }

            return units;
        }

        /// <summary>
        /// 统一计算多组分各成分的Rate
        /// 公式：Rate = (1+MR)*DeductedAvg / Σ{(1+MRi)*DeductedAvgi}
        /// d 已经记在 <see cref="MultiFiberRowUnit.DeductedAvg"/> 里（扣完增量），这里不再单列一项。
        /// </summary>
        private List<CalculatedFiberResult> CalculateRates(List<CalculatedFiberResult> calculatedFiberResult)
        {
            // 单组分直接返回（Rate已是100%）
            if (calculatedFiberResult.All(c => c is SingleCalculatedFiberItem))
            {
                return calculatedFiberResult;
            }

            // 提取所有需要计算Rate的MultiFiberRowUnit（成分行，排除起始汇总行）
            var allComponentRows = calculatedFiberResult
                .OfType<MultiCalculatedFiberItem>()
                .SelectMany(m => m.MultiFiberRowUnits ?? new List<MultiFiberRowUnit>())
                .Where(r => !string.IsNullOrWhiteSpace(r.Sum))
                .Where(r => !r.Sum.Contains('/'))  // 排除起始行的缩写（如 E/T）
                .Select(r =>
                {
                    // 从 MoistureRegainMap 查回潮率（双组分父行走 EffectiveMoistureRegain）
                    var mr = EffectiveMoistureRegain(r);
                    return r with { MoistureRegain = mr };
                })
                .ToList();

            // 计算分母：所有成分的 (1+MR)*DeductedAvg 之和
            var denominator = allComponentRows.Sum(r =>
            {
                var factor = (1m + r.MoistureRegain / 100m) * EffectiveAvg(r);
                return factor;
            });

            if (denominator == 0) return calculatedFiberResult;  // 避免除零

            // 更新每个MultiCalculatedFiberItem中的成分行Rate
            var updatedItems = calculatedFiberResult.Select(item =>
            {
                if (item is not MultiCalculatedFiberItem multi) return item;

                var updatedRows = multi.MultiFiberRowUnits?.Select(row =>
                {
                    // 起始汇总行（Sum包含/）不计算Rate
                    if (string.IsNullOrWhiteSpace(row.Sum) || row.Sum.Contains('/'))
                    {
                        return row;
                    }

                    // 查回潮率：**算**用 Effective，**印**用 Displayed —— 双组分父行两者刻意不同。
                    var mr = EffectiveMoistureRegain(row);

                    // 计算分子
                    var numerator = (1m + mr / 100m) * EffectiveAvg(row);

                    // 计算Rate（不取整，保留全精度，最终格式化时统一取整）
                    var rate = numerator / denominator * 100m;

                    return row with
                    {
                        MoistureRegain = DisplayedMoistureRegain(row),
                        // "印不印"与"值是多少"是两件事：真值 0 要印 0.00%，查不到才留空。
                        MoistureRegainKnown = IsMoistureRegainKnown(row),
                        Rate = rate
                    };

                }).ToList();

                return multi with { MultiFiberRowUnits = updatedRows };

            }).Cast<CalculatedFiberResult>().ToList();

            return updatedItems;
        }

        /// <summary>
        /// 在每条纤维素父槽（<c>*cellulosic fibre</c> / <c>*Regenerated cellulose fibre</c>）之下
        /// **插入子纤维行**，让称量表看得出父行那 100% 是怎么拆的。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 纯展示：子行的 <see cref="MultiFiberRowUnit.Rate"/> 是父行 Rate 按**公定重量份额**
        /// （<c>pᵢ·(1+MRᵢ/100)</c> 归一，见 <see cref="CellulosicSubShares"/>）切出来的一份，
        /// 没有称量值（GSMTrail / RateTrail / Avg / Correct 全 0），因此不参加 Rate 分母
        /// （<see cref="CalculateRates"/> 已经跑完）、也不进结果表与成分数
        /// （那两处都跳过 <see cref="MultiFiberRowUnit.IsCellulosicSubRow"/>）。
        /// 录入的占比另存 <see cref="MultiFiberRowUnit.DeclaredShare"/>，只给称量表 Trial # 1 那一格印
        /// （2026-11-03）—— 它不参与上面任何算术。
        /// </para>
        /// <para>
        /// 父行 Rate 是未取整的全精度，而报告印两位小数，所以这里按 **F2** 切，
        /// 并让**最后一条吸收尾差**（仅当占比合计正好 100）——
        /// 报告上子行加起来正好等于父行印出的那个数，不会出现 50.00 + 50.00 却引出一分钱的差。
        /// 取整方式跟 <c>ToString("F2")</c> 一致用 AwayFromZero，否则中位数的行会和印出来的数对不上。
        /// </para>
        /// <para>
        /// 占比合计不等于 100 时**不吸收尾差**：那是录入本身没凑够 100，报告如实印各份，不替它凑整。
        /// </para>
        /// </remarks>
        private List<CalculatedFiberResult> AppendCellulosicSubRows(List<CalculatedFiberResult> calculatedFiberResult)
        {
            return calculatedFiberResult.Select(item =>
            {
                if (item is not MultiCalculatedFiberItem multi || multi.MultiFiberRowUnits is null)
                    return item;

                var expanded = new List<MultiFiberRowUnit>(multi.MultiFiberRowUnits.Count);

                foreach (var row in multi.MultiFiberRowUnits)
                {
                    expanded.Add(row);

                    var subs = ExpandedCellulosicSubFibers(row);
                    if (subs.Count == 0) continue;

                    var parentRate = decimal.Round(row.Rate, 2, MidpointRounding.AwayFromZero);
                    var absorbResidual = subs.Sum(s => s.Percentage) == 100m;
                    // 份额按**公定重量**分（wᵢ ∝ pᵢ·(1+MRᵢ/100)）：pᵢ 是净干重量份额，直接用它切
                    // 只在各子纤维回潮率相同时才成立（见 CellulosicSubWeights）。
                    var shares = CellulosicSubShares(row);
                    decimal allocated = 0m;

                    for (int i = 0; i < subs.Count; i++)
                    {
                        var sub = subs[i];

                        var rate = absorbResidual && i == subs.Count - 1
                            ? parentRate - allocated
                            : decimal.Round(parentRate * shares[i], 2, MidpointRounding.AwayFromZero);
                        allocated += rate;

                        // 回潮率与其余行同一套："表里有这个数就印（真值 0 也印 0.00%），查不到留空"。
                        var moistureRegain = FindMoistureRegain(sub.FiberName);

                        expanded.Add(new MultiFiberRowUnit
                        {
                            // Section 沿用父行 —— 适配器去重后这一格自然留空，称量瓶表那边会把它整行过滤掉
                            Section = row.Section,
                            Sum = sub.FiberName,
                            MoistureRegain = moistureRegain ?? 0m,
                            MoistureRegainKnown = moistureRegain is not null,
                            Rate = rate,
                            // 录入比例只给称量表 Trial # 1 那一格用；0 / 缺省视为没录，留空。
                            DeclaredShare = sub.Percentage > 0 ? sub.Percentage : null,
                            IsCellulosicSubRow = true
                        });
                    }
                }

                return multi with { MultiFiberRowUnits = expanded };
            }).ToList();
        }

        /// <summary>
        /// 在每条复合纤维父行（<c>Bicomponent Fiber</c> / <c>Biconstituent Fiber</c>）之下
        /// **插入两个组分子行**，让称量表看得出这一行是怎么拆的。
        /// </summary>
        /// <remarks>
        /// <para>
        /// 纯展示，与 <see cref="AppendCellulosicSubRows"/> 同一套约束：不参加 Rate 分母、
        /// 也不进结果表与成分数（那两处都跳过 <see cref="MultiFiberRowUnit.IsDisplaySubRow"/>）。
        /// <see cref="MultiFiberRowUnit.Rate"/> 只是父行印出的 Rate 按**拆干质量**切出来的一份。
        /// </para>
        /// <para>
        /// **Trial #1/#2 印子纤维各自录入的克重**：原样透传
        /// <see cref="BicomponentSubFiber.GSMTrail1"/> / <see cref="BicomponentSubFiber.GSMTrail2"/>，
        /// 不做换算 —— 即使「子行一 = 父行副本」那种录法会印出与父行相同的数。
        /// 其余列（RateTrail / Avg / Correct）仍空。<b>只是加印，不参与任何算术。</b>
        /// </para>
        /// <para>
        /// 份额必须与 Test Result 括号里的百分比同源 —— 直接复用 <see cref="DecomposeBicomponent"/>：
        /// 残留 = 子纤维最后一个，被溶解 = 父行总重 − 残留，各按自己名字的回潮率加权
        /// （<c>wᵢ = (gsm1+gsm2)·(1+MRᵢ/100)</c>，与 Rate 公式同一口径）。
        /// 顺序照录入顺序（subs[0] = 被溶解、subs[1] = 残留），与括号 `(s1 s2)` 一致。
        /// </para>
        /// <para>
        /// 只处理**恰好两条**子纤维 —— <see cref="DecomposeBicomponent"/> 与
        /// <see cref="PostProcessBicomponent"/> 都是这个前提；少于两条不插，维持改动前的输出。
        /// 拆不出质量（合计 &lt;= 0）时同样不插，绝不硬猜比例。
        /// </para>
        /// </remarks>
        private List<CalculatedFiberResult> AppendBicomponentSubRows(
            List<CalculatedFiberResult> calculatedFiberResult)
        {
            return calculatedFiberResult.Select(item =>
            {
                if (item is not MultiCalculatedFiberItem multi || multi.MultiFiberRowUnits is null)
                    return item;

                var expanded = new List<MultiFiberRowUnit>(multi.MultiFiberRowUnits.Count);

                foreach (var row in multi.MultiFiberRowUnits)
                {
                    expanded.Add(row);

                    if (!IsBicomponentFiber(row.Sum) || row.BicomponentSubFibers.Count != 2)
                        continue;

                    var subs = row.BicomponentSubFibers;
                    var (residueDry, dissolvedDry) = DecomposeBicomponent(
                        row.GSMTrail1, row.GSMTrail2, subs);
                    var dryTotal = residueDry + dissolvedDry;
                    if (dryTotal <= 0m) continue;

                    // 残留是**最后一个**（与 ResidueGsm / PostProcessBicomponent 同一口径）。
                    var weights = new[]
                    {
                        dissolvedDry,
                        residueDry,
                    };

                    var parentRate = decimal.Round(row.Rate, 2, MidpointRounding.AwayFromZero);
                    decimal allocated = 0m;

                    for (int i = 0; i < subs.Count; i++)
                    {
                        var rate = i == subs.Count - 1
                            ? parentRate - allocated
                            : decimal.Round(
                                parentRate * (weights[i] / dryTotal), 2, MidpointRounding.AwayFromZero);
                        allocated += rate;

                        // 回潮率与其余行同一套："表里有这个数就印（真值 0 也印 0.00%），查不到留空"。
                        var moistureRegain = FindMoistureRegain(subs[i].FiberName);

                        expanded.Add(new MultiFiberRowUnit
                        {
                            // Section 沿用父行 —— 适配器去重后这一格自然留空，称量瓶表那边会整行过滤掉
                            Section = row.Section,
                            Sum = subs[i].FiberName,
                            // Trial #1/#2 印**各自录入的克重**（原样，不做换算）。
                            GSMTrail1 = subs[i].GSMTrail1,
                            GSMTrail2 = subs[i].GSMTrail2,
                            MoistureRegain = moistureRegain ?? 0m,
                            MoistureRegainKnown = moistureRegain is not null,
                            Rate = rate,
                            IsBicomponentSubRow = true
                        });
                    }
                }

                return multi with { MultiFiberRowUnits = expanded };
            }).ToList();
        }

        /// <summary>
        /// 这一行是不是「纤维素父槽」—— 报告里按子纤维展开的那两条（普通 / 再生）。
        /// 闸门按名字判，与结果表 <see cref="ExtractComponents"/> 的展开口径同源，别各判各的。
        ///
        /// <para>
        /// 判据搬进 <see cref="FiberRowSlot"/>（2026-11-10）：显微镜图名单要用**同一个**闸门，
        /// 否则残留在非父槽行上的子纤维会有图、结果表里却没有这个成分。这里保留方法名当薄壳，
        /// 调用点一个不动。
        /// </para>
        /// </summary>
        private static bool IsCellulosicParent(string? fiberName)
            => FiberRowSlot.IsCellulosicParentSlot(fiberName);

        /// <summary>父槽下真正要展开的子纤维（名字非空、占比 &gt; 0）。</summary>
        private static List<CellulosicSubFiber> ExpandedCellulosicSubFibers(MultiFiberRowUnit row)
            => IsCellulosicParent(row.Sum)
                ? row.CellulosicSubFibers
                    .Where(s => !string.IsNullOrWhiteSpace(s.FiberName) && s.Percentage > 0)
                    .ToList()
                : new List<CellulosicSubFiber>();

        /// <summary>
        /// 计算结果、标签
        /// </summary>
        /// <param name="remarkLabel"></param>
        /// <param name="calculatedFiberResult"></param>
        /// <param name="standard">
        /// 本次这一份用的标准。**必须是入参、不能读 <see cref="Methods"/>** ——
        /// 多标准记录里两份共用同一个 <see cref="Methods"/> 列表，读它会让第 2 份沿用第 1 份的口径。
        /// </param>
        /// <returns></returns>
        private CalculatedRemarkResult GenerateRecommendedLabel(
            RemarkLabel remarkLabel, List<CalculatedFiberResult> calculatedFiberResult, string standard)
        {
            // AATCC 美标：原始 Rate < 5% 且不在豁免名单里的纤维 → 合并为 "other fiber(s)"
            // （规则与豁免见 CalculateFormattedResults 与 IsNamedBelowFivePercent，
            //  2026-11-08 起橡筋也在豁免名单里）。
            // 必须按**这一份自己的**标准判：读 Methods[0] 的话，单标准下与入参同值、行为不变，
            // 多标准下却会让 ISO 段拿到 AATCC 的合并口径（或反过来）。
            // 只喂 Recommendation 那一列 —— Test Result 照实测逐项点名，见下面 Results 的说明。
            var isAatcc = standard?.StartsWith("AATCC", StringComparison.OrdinalIgnoreCase) == true;

            // 国标（FZ/T 01057）：结果行里的纤维名印成 `English中文`。
            // 判据同样读**入参**、不读 Methods，理由与上面 isAatcc 一字不差。
            // 与 AATCC 天然互斥 —— 一个标准串不可能既是 FZ/T 又是 AATCC。
            var isGb = FiberChineseName.IsChineseReport(standard);

            // 报告上的**显示名**策略（亚麻 / 氨纶 / 金属纤维 / 金属镀膜纤维 / 橡筋 / 锦纶 / 粘纤 / 莫代尔·莱赛尔），
            // 按本份标准一张表选（见 ReportFiberNaming.For）。
            // 两列都要改，所以不能复用 isAatcc（那只喂 Recommendation 的亚 5% 聚合）。
            // 只改印出来的名字 —— 查表、排序、去重仍用录入名（见 ResultFiberName）。
            var naming = ReportFiberNaming.For(standard, isGb, isAatcc);

            var result = new CalculatedRemarkResult {
                RecommendedLabel = new List<string>(remarkLabel.RecommendedLabel),
                ResultRemark = remarkLabel.ResultRemark,
                LabelRemark = remarkLabel.LabelRemark,
                JudgmentLabelRemark = remarkLabel.JudgmentLabelRemark,
                LanguageLabelRemark = remarkLabel.LanguageLabelRemark,
                VerifyResult = remarkLabel.VerifyResult,
                // Test Result **不传 isAatcc**：AATCC 的亚 5% 聚合只作用于推荐标签。
                // 显示名两列同值，所以两处都传 naming。
                Results = CalculateFormattedResults(calculatedFiberResult, 1, "F1", false, isGb, naming),     //不传 isAatcc
                Recommendation = CalculateFormattedResults(calculatedFiberResult, 0, "F0", isAatcc, isGb, naming)
            };

            // Bicomponent/Biconstituent 格式化后处理
            result = result with
            {
                Results = PostProcessBicomponent(result.Results, calculatedFiberResult, "F1", isGb),
                Recommendation = PostProcessBicomponent(result.Recommendation, calculatedFiberResult, "F0", isGb)
            };

            // 结果行保持 `{pct}% {name}` 原样，**不再补行首空格**：
            // 模板已拆成 percent/name 两列，适配器 SplitFiberResultLine 会 Trim 行首空白，
            // 补齐到不了报告；竖列对齐由单元格承担（percent 列在模板里是 w:jc="right"）。
            return result;
        }

        /// <summary>亚 5% 聚合行的单数写法。</summary>
        private const string OtherFiber = "other fiber";

        /// <summary>亚 5% 聚合行的复数写法（聚合了 2 项及以上时用，见 <see cref="CalculateFormattedResults"/> 第 1.5 步）。</summary>
        private const string OtherFibers = "other fibers";

        /// <summary>
        /// 通用计算方法：提取成分、四舍五入、调整最大项、格式化
        /// </summary>
        /// <param name="calculatedFiberResult">计算结果</param>
        /// <param name="decimalPlaces">保留小数位（0=整数, 1=1位小数）</param>
        /// <param name="format">格式化字符串（F0 或 F1）</param>
        /// <param name="isAatcc">
        /// 是否做亚 5% 聚合。**只有 Recommendation 那一列传 true**；Test Result 一律传 false
        /// （检验结果照实测逐项点名）。
        /// </param>
        /// <param name="useChineseNames">
        /// 本份是否国标 —— 纤维名印成 `English中文`。
        /// **只加在名字位置**（第一个 `%` 之后），所以下游的 <see cref="PostProcessBicomponent"/>
        /// 整行重写时取不到它 —— 复合纤维父行的中文由它**自己**拼（2026-11-12 起），不在这里特判。
        /// </param>
        /// <param name="naming">
        /// 本份的显示名策略（亚麻 / 氨纶 / 金属纤维 / 橡筋 / 锦纶）。null 等同照录入。
        /// **先改名、后中文化**。
        /// </param>
        private List<string> CalculateFormattedResults(List<CalculatedFiberResult> calculatedFiberResult, int decimalPlaces, string format, bool isAatcc = false, bool useChineseNames = false, ReportFiberNaming? naming = null)
        {
            // 本份含复合纤维时，其余 Polyamide/Nylon 的中文改印「聚酰胺」，与父行同一叫法
            // （页脚印「聚酰胺纤维」，见 DisplayNameForReport 的 inCompositeContext）。
            var inCompositeContext = calculatedFiberResult
                .OfType<MultiCalculatedFiberItem>()
                .Any(m => m.MultiFiberRowUnits?.Any(r => IsBicomponentFiber(r.Sum)) == true);

            // 单组分：每个纤维固定 100%，不求和。
            // `{Sample}:  100% {Name}` 冒号后**固定两个空格**，是外观约定（Arial 下两个空格才等于
            // 一个数字宽），不是行首补齐，别合并成一个。
            if (calculatedFiberResult.All(c => c is SingleCalculatedFiberItem))
            {
                return calculatedFiberResult
                    .OfType<SingleCalculatedFiberItem>()
                    .Select(s => $"{s.Sample}:  100% {ResultFiberName(s.FiberName, useChineseNames, naming, inCompositeContext)}")
                    .ToList();
            }

            // 1. 提取原始成分数据
            var rawComponents = ExtractComponents(calculatedFiberResult);

            // 1.5 AATCC 美标（16 CFR § 303.3(a)）：原始 Rate < 5% 的纤维**不得写通用名**，一律并成一行。
            //     豁免名单见 IsNamedBelowFivePercent（弹性纤维 / 橡筋 / 羊毛）。
            if (isAatcc)
            {
                var normal = new List<(string Name, decimal Rate)>();
                decimal otherSum = 0m;
                int otherCount = 0;

                foreach (var c in rawComponents)
                {
                    if (c.Rate < 5m && !IsNamedBelowFivePercent(c.Name))
                    {
                        otherSum += c.Rate;
                        otherCount++;
                    }
                    else
                    {
                        normal.Add(c);
                    }
                }

                // 法规原文：只有 1 个 → "other fiber"；多个 → **聚合**为 "other fibers"。
                // 判据用 otherCount（聚合了几项）而不是 otherSum（合计百分比）—— 单复数是"几项"的问题。
                // 外层的 otherSum > 0 守卫沿用改动前：全是 0% 时不产生这一行。
                if (otherSum > 0)
                    normal.Add((otherCount > 1 ? OtherFibers : OtherFiber, otherSum));

                rawComponents = normal;
            }

            // 2. 四舍五入
            var rounded = rawComponents
                .Select(c => new
                {
                    c.Name,
                    // 原始值一路带着走：**排序键是它，不是 RoundedRate**（理由见第 5 步）。
                    c.Rate,
                    RoundedRate = Math.Round(c.Rate, decimalPlaces, MidpointRounding.AwayFromZero)
                })
                .ToList();

            // 2.5 取整后 0% → 1%，最大项同步扣减
            for (int i = 0; i < rounded.Count; i++)
            {
                if (rounded[i].RoundedRate == 0m)
                {
                    rounded[i] = new { rounded[i].Name, rounded[i].Rate, RoundedRate = 1m };
                    var maxIdx = 0;
                    for (int j = 1; j < rounded.Count; j++)
                        if (rounded[j].RoundedRate > rounded[maxIdx].RoundedRate) maxIdx = j;
                    rounded[maxIdx] = new { rounded[maxIdx].Name, rounded[maxIdx].Rate,
                        RoundedRate = rounded[maxIdx].RoundedRate - 1m };
                }
            }

            // 一个成分都提不出来：脏数据（如克重全 0），或 AATCC 把每一行都折进 other 而
            // otherSum 恰为 0 以致连聚合行都没产生。这里直接交空列表 —— 报告侧少印一行，
            // 但不能让下面的 .First() 抛，一处脏数据不该把整份报告生成打挂（真实期 23 条踩过）。
            if (rounded.Count == 0) return new List<string>();

            // 3. 计算总和
            var sum = rounded.Sum(r => r.RoundedRate);

            // 4. 调整最大项（无论大于还是小于100）
            if (sum != 100m)
            {
                var diff = 100m - sum;  // 正数=需要加，负数=需要减
                var maxItem = rounded.OrderByDescending(r => r.RoundedRate).First();

                for (int i = 0; i < rounded.Count; i++)
                {
                    if (rounded[i].Name == maxItem.Name)
                    {
                        rounded[i] = new
                        {
                            rounded[i].Name,
                            rounded[i].Rate,
                            RoundedRate = rounded[i].RoundedRate + diff  // 加或减差值
                        };
                        break;
                    }
                }
            }

            // 5. 格式化输出（亚 5% 的聚合行排**最后**，其余按 Rate 从大到小排序）
            //    16 CFR § 303.16(a)(1)（羊毛制品见 § 300.3(b)）：通用名按占比由多到少排列，
            //    "other fiber" / "other fibers" 必须出现在末尾。
            //
            //  ⚠️ 排序键必须是**原始 Rate，不能是 RoundedRate**：
            //  本方法被同一个记录调两次，取位不同（Test Result 1 位 / Recommendation 0 位），
            //  用取整值排就会出现"一边还分得出大小、另一边已经全平"的情况 ——
            //  全平那边退化成输入顺序，于是两列顺序对不上。
            return rounded
                .OrderBy(r => IsOtherFiberLine(r.Name) ? 1 : 0)
                .ThenByDescending(r => r.Rate)
                .Select(r => $"{r.RoundedRate.ToString(format)}% {ResultFiberName(r.Name, useChineseNames, naming, inCompositeContext)}")
                .ToList();
        }

        /// <summary>
        /// 亚麻显示名：`AsEntered` 照录入原样，另两种把 Linen/Flax 统一成其中一个拼法。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum LinenFlaxNaming
        {
            AsEntered,
            Flax,
            Linen,
        }

        /// <summary>
        /// 氨纶显示名：`AsEntered` 照录入原样，另三种把 Elastane/Spandex 统一成其中一个拼法。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        ///
        /// 录入名是 `Polyurethane` 的记录**不在此列** —— 规则只覆盖 elastane/spandex 两种写法，
        /// 录什么印什么（见 <see cref="FiberTokens.IsElastane"/>）。
        /// </summary>
        private enum ElastaneNaming
        {
            AsEntered,
            Elastane,
            Spandex,
            Polyurethane,
        }

        /// <summary>
        /// 金属纤维显示名：`AsEntered` 照录入原样，`Metal` 统一印 `Metal`（AATCC 用）。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum MetalNaming
        {
            AsEntered,
            Metal,
        }

        /// <summary>
        /// 金属镀膜纤维显示名：`AsEntered` 照录入原样，
        /// `MetallisedFibre` 印英式单数（ISO 用），
        /// `MetallisedFibreOrMetallic` 其余写法归成英式单数、录入 <c>Metallic</c> 的保留原词（AATCC 用），
        /// `MetallizedFibres` 印美式复数（国标用）。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum MetallizedNaming
        {
            AsEntered,
            MetallisedFibre,
            MetallisedFibreOrMetallic,
            MetallizedFibres,
        }

        /// <summary>
        /// 橡筋显示名：`AsEntered` 照录入原样，`Elastodiene` 统一印 Elastodiene（国标/ISO 用）。
        /// 美标（AATCC）2026-12-19 起照录入 —— Rubber 与 Elastodiene 两个词都可以。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum ElastodieneNaming
        {
            AsEntered,
            Elastodiene,
        }

        /// <summary>
        /// 锦纶显示名：`AsEntered` 照录入原样，`Polyamide` 统一印 `Polyamide`（国标用）。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum PolyamideNaming
        {
            AsEntered,
            Polyamide,
        }

        /// <summary>
        /// 粘纤显示名：`AsEntered` 照录入原样，另两种把 Viscose/Rayon 统一成其中一个名字。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum ViscoseNaming
        {
            AsEntered,
            Viscose,
            Rayon,
        }

        /// <summary>
        /// 莫代尔 / 莱赛尔的显示名：`AsEntered` 照录入原样，
        /// `JisParenthetical` 印成 `Regenerated fiber (Modal)` / `Regenerated fiber (Lyocell)`。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private enum RegeneratedNaming
        {
            AsEntered,
            JisParenthetical,
        }

        /// <summary>
        /// 报告上的纤维**显示名**策略 —— 亚麻、氨纶、金属纤维、金属镀膜纤维、橡筋、锦纶、粘纤、莫代尔/莱赛尔
        /// 合在一处，按本份标准选一次。
        /// 只影响印出来的名字，不进任何取值/排序/聚合的键。
        /// </summary>
        private sealed class ReportFiberNaming
        {
            /// <summary>全照录入（无规则命中时的默认值）。</summary>
            public static readonly ReportFiberNaming AsEntered =
                new(LinenFlaxNaming.AsEntered, ElastaneNaming.AsEntered, MetalNaming.AsEntered,
                    MetallizedNaming.AsEntered,
                    ElastodieneNaming.AsEntered, PolyamideNaming.AsEntered, ViscoseNaming.AsEntered,
                    RegeneratedNaming.AsEntered);

            private ReportFiberNaming(LinenFlaxNaming linen, ElastaneNaming elastane, MetalNaming metal,
                                      MetallizedNaming metallized,
                                      ElastodieneNaming elastodiene, PolyamideNaming polyamide,
                                      ViscoseNaming viscose, RegeneratedNaming regenerated)
            {
                Linen = linen;
                Elastane = elastane;
                Metal = metal;
                Metallized = metallized;
                Elastodiene = elastodiene;
                Polyamide = polyamide;
                Viscose = viscose;
                Regenerated = regenerated;
            }

            private LinenFlaxNaming Linen { get; }
            private ElastaneNaming Elastane { get; }
            private MetalNaming Metal { get; }
            private MetallizedNaming Metallized { get; }
            private ElastodieneNaming Elastodiene { get; }
            private PolyamideNaming Polyamide { get; }
            private ViscoseNaming Viscose { get; }
            private RegeneratedNaming Regenerated { get; }

            /// <summary>
            /// 按本份标准选策略。`isGb`/`isAatcc` 由调用方传入，避免同一个判据在本类里再写一遍。
            ///
            /// ⚠️ **Korea 必须排在 AATCC 之前**：库里的 Korea 值是 `AATCC TM20-2021 … (Korea)`，
            /// `StartsWith("AATCC")` 同时成立。与 <c>MoistureRegainResolver</c> 里
            /// 「AATCC 优先、Korea 兜底」的顺序**相反** —— 那边是取回潮率，两件事判据不同，别顺手统一。
            ///
            /// ISO 用 `Contains("ISO")`，把 `DIN EN ISO 1833` / `EN ISO 1833` / `BS EN ISO 1833`
            /// 三族同构采标一并算进来；CAN / AS / Regulation (Eu) 不算，照录入。
            /// </summary>
            public static ReportFiberNaming For(string? standard, bool isGb, bool isAatcc)
            {
                // Korea 刻意落在 AATCC 之前、且不继承 AATCC 的短名（Metal）。
                if (standard?.Contains("Korea", StringComparison.OrdinalIgnoreCase) == true)
                    return new ReportFiberNaming(LinenFlaxNaming.AsEntered, ElastaneNaming.Polyurethane, MetalNaming.AsEntered,
                        MetallizedNaming.AsEntered,
                        ElastodieneNaming.AsEntered, PolyamideNaming.AsEntered, ViscoseNaming.Rayon,
                        RegeneratedNaming.AsEntered);

                if (isGb)
                    return new ReportFiberNaming(LinenFlaxNaming.Flax, ElastaneNaming.Elastane, MetalNaming.AsEntered,
                        MetallizedNaming.MetallizedFibres,
                        ElastodieneNaming.Elastodiene, PolyamideNaming.Polyamide, ViscoseNaming.Viscose,
                        RegeneratedNaming.AsEntered);

                if (isAatcc)
                    return new ReportFiberNaming(LinenFlaxNaming.Linen, ElastaneNaming.AsEntered, MetalNaming.Metal,
                        MetallizedNaming.MetallisedFibreOrMetallic,
                        ElastodieneNaming.AsEntered, PolyamideNaming.AsEntered, ViscoseNaming.AsEntered,
                        RegeneratedNaming.AsEntered);

                if (standard?.StartsWith("CNS", StringComparison.OrdinalIgnoreCase) == true)
                    return new ReportFiberNaming(LinenFlaxNaming.AsEntered, ElastaneNaming.Spandex, MetalNaming.AsEntered,
                        MetallizedNaming.AsEntered,
                        ElastodieneNaming.AsEntered, PolyamideNaming.AsEntered, ViscoseNaming.AsEntered,
                        RegeneratedNaming.AsEntered);

                // JIS：莫代尔 / 莱赛尔印成「大类名 (具体纤维)」，见 RegeneratedNaming；
                // 亚麻只能用 Flax（2026-12-19 用户裁定）。
                if (standard?.StartsWith("JIS", StringComparison.OrdinalIgnoreCase) == true)
                    return new ReportFiberNaming(LinenFlaxNaming.Flax, ElastaneNaming.Polyurethane, MetalNaming.AsEntered,
                        MetallizedNaming.AsEntered,
                        ElastodieneNaming.AsEntered, PolyamideNaming.AsEntered, ViscoseNaming.Rayon,
                        RegeneratedNaming.JisParenthetical);

                if (standard?.Contains("ISO", StringComparison.OrdinalIgnoreCase) == true)
                    return new ReportFiberNaming(LinenFlaxNaming.AsEntered, ElastaneNaming.Elastane, MetalNaming.AsEntered,
                        MetallizedNaming.MetallisedFibre,
                        ElastodieneNaming.Elastodiene, PolyamideNaming.AsEntered, ViscoseNaming.Viscose,
                        RegeneratedNaming.AsEntered);

                return AsEntered;
            }

            /// <summary>
            /// 只改名，不做中文化。七条规则各管各的纤维名，先后无影响。
            ///
            /// 最前面先把 **ISO 专用锦纶**（`Nylon (ISO 6.25%)` / `Polyamide (ISO 6.25%)`）
            /// 归一成 `Nylon` / `Polyamide` —— 那是下拉里的区分标识，报告上一律印原名。
            /// 归一放在最前，下面国标那条「Polyamide」规则才吃得到它。
            /// </summary>
            public string Apply(string name)
            {
                name = FiberTokens.DisplayBaseName(name);

                if (Metal != MetalNaming.AsEntered && FiberTokens.IsMetalFibre(name))
                    return "Metal";

                // 金属镀膜纤维与上面那支互斥（IsMetalFibre 不认 Metallised/Metallic），先后无影响。
                if (Metallized != MetallizedNaming.AsEntered && FiberTokens.IsMetallizedFibre(name))
                {
                    if (Metallized == MetallizedNaming.MetallizedFibres)
                        return "Metallized fibres";

                    // 美标：录入俗称 `Metallic` 的保留原词，其余写法照样归成英式单数。
                    if (Metallized == MetallizedNaming.MetallisedFibreOrMetallic
                        && FiberTokens.IsMetallicShorthand(name))
                        return "Metallic";

                    return "Metallised fibre";
                }

                if (Polyamide != PolyamideNaming.AsEntered && FiberTokens.IsPolyamideOrNylon(name))
                    return "Polyamide";

                if (Viscose != ViscoseNaming.AsEntered && FiberTokens.IsViscoseOrRayon(name))
                    return Viscose == ViscoseNaming.Viscose ? "Viscose" : "Rayon";

                // JIS：大类名 + 括号内具体纤维（Modal / Lyocell 两项）。
                if (Regenerated == RegeneratedNaming.JisParenthetical && FiberTokens.IsModal(name))
                    return "Regenerated fiber (Modal)";

                if (Regenerated == RegeneratedNaming.JisParenthetical && FiberTokens.IsLyocell(name))
                    return "Regenerated fiber (Lyocell)";

                if (Elastodiene != ElastodieneNaming.AsEntered && FiberTokens.IsElastodieneOrRubber(name))
                    return "Elastodiene";

                if (Elastane != ElastaneNaming.AsEntered && FiberTokens.IsElastane(name))
                {
                    return Elastane switch
                    {
                        ElastaneNaming.Elastane => "Elastane",
                        ElastaneNaming.Spandex => "Spandex",
                        _ => "Polyurethane",
                    };
                }

                return Linen switch
                {
                    LinenFlaxNaming.Flax when FiberTokens.IsLinenOrFlax(name) => "Flax",
                    LinenFlaxNaming.Linen when FiberTokens.IsLinenOrFlax(name) => "Linen",
                    _ => name,
                };
            }
        }

        /// <summary>
        /// 报告上印的纤维名：先按体系改名（亚麻 / 氨纶 / 金属纤维 / 金属镀膜纤维 / 橡筋 / 锦纶 / 粘纤 / 莫代尔·莱赛尔），
        /// 国标且查得到中文 → `English中文`，否则原样。本份含复合纤维时，
        /// Polyamide/Nylon 不走库里的「锦纶」，改印「聚酰胺」（与父行同一叫法）。
        ///
        /// 这里是**唯一的**取名口，单组分与多组分两条格式化分支都走它 ——
        /// 排序、去重、亚 5% 聚合一律仍用英文原名做键，改名与中文化只发生在最后拼串那一步。
        ///
        /// ⚠️ **先改名、后中文化**：`Flax`/`Linen` 在 fiber_database 里中文名同为"亚麻"、
        /// `Elastane`/`Spandex` 同为"氨纶"、`Polyamide`/`Nylon` 同为"锦纶"、
        /// `Viscose`/`Rayon` 同为"粘纤" ——
        /// 顺序反过来会印成 `Linen亚麻` / `Spandex氨纶` / `Nylon锦纶` / `Rayon粘纤`。
        /// </summary>
        private string ResultFiberName(string name, bool useChineseNames, ReportFiberNaming? naming,
            bool inCompositeContext = false)
        {
            var printed = naming?.Apply(name) ?? name;

            if (!useChineseNames) return printed;

            // 含复合纤维时改用报告口径的「聚酰胺」，不取库里的「锦纶」。
            if (inCompositeContext && FiberTokens.IsPolyamideOrNylon(printed))
                return printed + FiberChineseName.CompositePolyamideName;

            return FiberChineseName.Localize(printed, _fiberChineseNames);
        }

        /// <summary>
        /// 报告显示名 —— 与 Test Result 同一套两步：先按标准改拼法，再按国标加中文。
        /// 页脚 MR 汇总用它（适配器拿不到 private 的 <see cref="ReportFiberNaming"/>）。
        ///
        /// <paramref name="methods"/> 传 <c>AnalysisResult.Methods</c>，<paramref name="useChineseNames"/>
        /// 传 <c>AnalysisResult.UseChineseNames</c>：
        /// · 国标闸门必须用那个布尔，**不能**对 methods 调 <c>IsChineseReport</c> ——
        ///   国标的 Methods 是 `FZ/T 01057.1-4…` 渲染链，精确等值不成立；
        /// · AATCC/Korea/CNS/JIS/AS/Regulation 的 Methods 是标准原文，
        ///   ISO/DIN/EN/BS 的是含 `ISO` 的渲染链，<c>For</c> 的判据都仍然成立；
        /// · Korea 先于 AATCC 的顺序也不受影响（Korea 串逐字留在 Methods 里）。
        ///
        /// <paramref name="inCompositeContext"/> 只有页脚传真值：本段含复合纤维时，
        /// 中文 `锦纶` 改印 `聚酰胺纤维`，与父行的 `聚酰胺` 对齐。
        /// </summary>
        public static string DisplayNameForReport(
            string name, string? methods, bool useChineseNames,
            IReadOnlyDictionary<string, string>? chineseNames,
            bool inCompositeContext = false)
        {
            var naming = ReportFiberNaming.For(
                methods,
                useChineseNames,
                methods?.StartsWith("AATCC", StringComparison.OrdinalIgnoreCase) == true);

            var printed = naming.Apply(name);

            var localized = useChineseNames ? FiberChineseName.Localize(printed, chineseNames) : printed;

            // 本段含复合纤维时，页脚的中文 `锦纶` 改印 `聚酰胺纤维`。
            // 只影响页脚这一个调用方 —— 结果行/称量表不走这里。
            return useChineseNames && inCompositeContext
                ? FiberChineseName.CompositeFooterName(localized)
                : localized;
        }

        /// <summary>
        /// 亚 5% 却**仍然点名**的纤维 —— 16 CFR § 303.3(a) 的豁免与实验室裁定：
        ///
        /// · **弹性纤维**（<see cref="FiberTokens.IsElastane"/>）：§ 303.3(a) 的功能性例子就是
        ///   4% spandex（"96 percent acetate, 4 percent spandex"），代码只认这一例。原文另一例是
        ///   2% nylon，但"某项小比例纤维有没有明确功能"要实验室逐单判，程序替它断言不如老实合并。
        /// · **橡筋**（<see cref="FiberTokens.IsElastodieneOrRubber"/>）：
        ///   美标下 Rubber / Elastodiene 一律点名，不并进 other fiber。谓词与弹性纤维分开
        ///   （ISO 方法链口径不受影响，见该谓词注释）。
        /// · **羊毛**：§ 300.3(b)（羊毛法）—— 羊毛/回收羊毛**无论多少都得点名带百分比**。
        ///   名单见 <see cref="FiberTokens.IsWoolFamily"/>，比"动物纤维"窄得多。
        ///
        /// 只管**点不点名**，不管排序 —— 排序见 <see cref="CalculateFormattedResults"/> 第 5 步。
        /// </summary>
        private static bool IsNamedBelowFivePercent(string name)
            => FiberTokens.IsElastane(name)
            || FiberTokens.IsElastodieneOrRubber(name)
            || FiberTokens.IsWoolFamily(name);

        /// <summary>是不是亚 5% 的聚合行 —— § 303.16(a)(1) 要求它排在最后，两种写法都算。</summary>
        private static bool IsOtherFiberLine(string name)
            => name.Equals(OtherFiber, StringComparison.OrdinalIgnoreCase)
            || name.Equals(OtherFibers, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// 从计算结果中提取成分名称和原始Rate
        /// </summary>
        private List<(string Name, decimal Rate)> ExtractComponents(List<CalculatedFiberResult> calculatedFiberResult)
        {
            var components = new List<(string Name, decimal Rate)>();

            foreach (var item in calculatedFiberResult)
            {
                switch (item)
                {
                    case SingleCalculatedFiberItem single:
                        components.Add((single.FiberName, single.Rate));
                        break;

                    case MultiCalculatedFiberItem multi when multi.MultiFiberRowUnits != null:
                        foreach (var r in multi.MultiFiberRowUnits)
                        {
                            // 父槽下插的展示子行先跳过：它们的那一份已经由下面这支 "父行 × 占比" 展开过，
                            // 放进来就会被算两遍（50% 变 100%）。复合纤维子行同理 —— 父行那一份照旧
                            // 由 PostProcessBicomponent 带括号印出。
                            if (r.IsDisplaySubRow)
                                continue;

                            if (string.IsNullOrWhiteSpace(r.Sum) || r.Sum.Contains('/'))
                                continue;  // 排除缩写拼接的起始行（如 E/T）

                            // cellulosic fibre 展开为子纤维：份额与称量表子行同源（同一份 CellulosicSubShares），
                            // 别在这里另算一遍 pᵢ/100 —— 那会印出两套数。
                            if (IsCellulosicParent(r.Sum) && r.CellulosicSubFibers.Count > 0)
                            {
                                var subs = ExpandedCellulosicSubFibers(r);
                                var shares = CellulosicSubShares(r);
                                for (int s = 0; s < subs.Count; s++)
                                    components.Add((subs[s].FiberName, r.Rate * shares[s]));
                            }
                            else if (IsBicomponentFiber(r.Sum) && r.BicomponentSubFibers.Count > 0)
                            {
                                // bicomponent：只加父行，子纤维由 PostProcessBicomponent 处理
                                components.Add((r.Sum, r.Rate));
                            }
                            else
                            {
                                components.Add((r.Sum, r.Rate));
                            }
                        }
                        break;
                }
            }

            // 合并同名纤维（拆分和溶解中有相同纤维时百分比相加）
            components = components
                .GroupBy(c => c.Name)
                .Select(g => (g.Key, g.Sum(c => c.Rate)))
                .ToList();

            return components;
        }

        /// <summary>按名字查回潮率，**查不到折成 0** —— 算术路径要的就是这个，别改。</summary>
        private decimal LookupMoistureRegain(string fiberName) => FindMoistureRegain(fiberName) ?? 0m;

        /// <summary>
        /// 按名字查回潮率；**查不到返回 null**。
        ///
        /// 与 <see cref="LookupMoistureRegain"/> 唯一的区别就是"查不到"这个返回值：
        /// 那个折成 0 喂算术，这个留着 null，好让报告分得清
        /// 「表里就是 0」和「没有这个数」（见 <see cref="IsMoistureRegainKnown"/>）。
        /// </summary>
        private decimal? FindMoistureRegain(string fiberName)
        {
            if (string.IsNullOrWhiteSpace(fiberName) || _moistureRegainMap.Count == 0)
                return null;

            if (_moistureRegainMap.TryGetValue(fiberName, out var exact))
                return exact;

            // 大小写不敏感兜底。用显式循环而不是 FirstOrDefault ——
            // 后者没匹配上时返回 default，Key 是 null，得靠"字典不允许 null 键"来判，太绕。
            foreach (var kv in _moistureRegainMap)
            {
                if (string.Equals(kv.Key, fiberName, StringComparison.OrdinalIgnoreCase))
                    return kv.Value;
            }
            return null;
        }

        /// <summary>
        /// 这个成分行的回潮率**该不该印到报告上**。
        ///
        /// 三道闸，缺一不可：
        /// ① 纤维表里真有这个数 —— **真值 0 也算有**；
        /// ② 不是双组分父行 —— 父行那个加权值只用来算，不上报告；
        /// ③ 不是纤维素父槽 —— 它本身没有回潮率（见 <see cref="CellulosicMoistureRegain"/>），
        ///    折算出来的那个数只用来算。子纤维各自的行照常印。
        ///
        /// 不满足时 MR 栏留空、页脚也不列这一条（适配器两处用的是同一判据）。
        /// 组头行（`Sum` 是 `M/E/S` 这种缩写串）走①就被挡下了。
        /// </summary>
        private bool IsMoistureRegainKnown(MultiFiberRowUnit row)
            => !IsBicomponentFiber(row.Sum)
               && !IsCellulosicParent(row.Sum)
               && FindMoistureRegain(row.Sum) is not null;

        /// <summary>
        /// 某个成分行**用来算**的回潮率。
        ///
        /// 两类父行不能按名字查，各有自己的折算：
        /// **纤维素父槽**（`*cellulosic fibre` / `*Regenerated cellulose fibre`）本身没有回潮率，
        /// 由子纤维按占比折算（见 <see cref="CellulosicMoistureRegain"/>）；
        /// **双组分父行**（`Bicomponent Fiber` / `Biconstituent Fiber`）不在 `fiber_database` 里，
        /// 按两个子成分拆开、各按自己的回潮率折干后相加，再折成加权回潮率：干重/湿重 − 1
        /// （见 <see cref="DecomposeBicomponent"/>）。
        ///
        /// 其余行、子行不足两条、或拆不出质量 / 子纤维查不到回潮率时，一律退回按名字查表
        /// —— 逐字是改动前的行为。
        /// </summary>
        private decimal EffectiveMoistureRegain(MultiFiberRowUnit row)
        {
            if (IsCellulosicParent(row.Sum))
                return CellulosicMoistureRegain(row) ?? LookupMoistureRegain(row.Sum);

            if (!IsBicomponentFiber(row.Sum) || row.BicomponentSubFibers.Count < 2)
                return LookupMoistureRegain(row.Sum);

            var parentWet = row.GSMTrail1 + row.GSMTrail2;
            var (residueDry, dissolvedDry) = DecomposeBicomponent(
                row.GSMTrail1, row.GSMTrail2, row.BicomponentSubFibers);
            if (parentWet == 0 || residueDry + dissolvedDry == 0)
                return LookupMoistureRegain(row.Sum);

            return (residueDry + dissolvedDry) / parentWet * 100m - 100m;
        }

        /// <summary>
        /// 纤维素父槽的回潮率**由子纤维折算**：<c>MR = Σ(pᵢ·(1+MRᵢ/100)) ÷ Σpᵢ × 100 − 100</c>，
        /// 即各子纤维回潮率按净干占比 <c>pᵢ</c> 加权。
        ///
        /// <para>
        /// <c>pᵢ</c> 是**净干重量**份额（与称量表 <see cref="MultiFiberRowUnit.Avg"/> 同一口径），
        /// 公定重量权重是 <c>pᵢ·(1+MRᵢ/100)</c>，两者之比就是父槽的 <c>(1+MR/100)</c>。
        /// 单条 100% / 13.00 → 13.00；棉 50 / 亚麻 50 → (50·1.085 + 50·1.12) ÷ 100 − 1 = 10.25%。
        /// </para>
        /// <para>
        /// **不能写成调和平均**：那等于把 <c>pᵢ</c> 当公定重量份额，与称量表的 Avg 口径矛盾 ——
        /// 棉/亚麻 50/50 会折成 10.22 而不是 10.25，且子行 Rate 会被直接拆成 50.00 / 50.00。
        /// </para>
        /// <para>
        /// 再生那几个子纤维在每一列都同值，折算结果与表里父槽那格一样 —— Rate 零漂移；
        /// 天然侧混录（棉 8.5 / 麻 12.0）才会动。
        /// </para>
        /// <para>
        /// 返回 <c>null</c> 的三种情况（调用方退回按名字查表，即改动前的行为）：没录子纤维；
        /// 有子纤维的回潮率查不到；或查到的值 <c>&lt;= 0</c> —— 表里的 0.00 表示"该标准未收录"
        /// （见 `Scripts/InitFiberDatabase.sql`），拿它折干会把父行压得离谱。
        /// </para>
        /// </summary>
        private decimal? CellulosicMoistureRegain(MultiFiberRowUnit row)
        {
            var weights = CellulosicSubWeights(row);
            if (weights is null) return null;

            var netDry = weights.Sum(w => w.NetDry);
            var official = weights.Sum(w => w.Official);
            if (netDry <= 0m || official <= 0m) return null;

            return official / netDry * 100m - 100m;
        }

        /// <summary>
        /// 父槽下每条子纤维的**净干**占比 <c>pᵢ</c> 与**公定**权重 <c>pᵢ·(1+MRᵢ/100)</c>。
        ///
        /// <para>
        /// 父槽的 Rate 是公定口径，分给子纤维必须按公定权重分：
        /// <c>Rateᵢ = 父行 Rate × 公定ᵢ ÷ Σ公定</c>。直接按 <c>pᵢ</c> 分只在各子纤维回潮率相同时才碰巧成立。
        /// </para>
        /// <para>
        /// 任一条子纤维的回潮率查不到或 <c>&lt;= 0</c> 时返回 <c>null</c>：调用方退回按 <c>pᵢ</c> 分、
        /// 父槽退回按名字查表 —— 改动前的行为。不能把查不到的当 0 折干（那会让它凭空占重）。
        /// </para>
        /// </summary>
        private List<(CellulosicSubFiber Sub, decimal NetDry, decimal Official)>? CellulosicSubWeights(
            MultiFiberRowUnit row)
        {
            if (!IsCellulosicParent(row.Sum)) return null;

            var subs = ExpandedCellulosicSubFibers(row);
            if (subs.Count == 0) return null;

            var weights = new List<(CellulosicSubFiber Sub, decimal NetDry, decimal Official)>(subs.Count);
            foreach (var sub in subs)
            {
                var moistureRegain = FindMoistureRegain(sub.FiberName);
                if (moistureRegain is null || moistureRegain.Value <= 0m) return null;

                weights.Add((sub, sub.Percentage, sub.Percentage * (1m + moistureRegain.Value / 100m)));
            }

            return weights;
        }

        /// <summary>
        /// 父槽下每条子纤维占父行的份额（0~1，与 <see cref="ExpandedCellulosicSubFibers"/> 同序）。
        /// 回潮率都可用时按公定权重分，否则退回按净干占比 <c>pᵢ</c> 分。
        ///
        /// 称量表子行与结果表展开**必须用同一份**，否则两处各印一套数。
        /// </summary>
        private List<decimal> CellulosicSubShares(MultiFiberRowUnit row)
        {
            var weights = CellulosicSubWeights(row);
            if (weights is null)
            {
                var subs = ExpandedCellulosicSubFibers(row);
                var netDryTotal = subs.Sum(s => s.Percentage);
                return netDryTotal <= 0m
                    ? subs.Select(_ => 0m).ToList()
                    : subs.Select(s => s.Percentage / netDryTotal).ToList();
            }

            var officialTotal = weights.Sum(w => w.Official);
            return officialTotal <= 0m
                ? weights.Select(_ => 0m).ToList()
                : weights.Select(w => w.Official / officialTotal).ToList();
        }

        /// <summary>
        /// 某个成分行**用来算**的重量份额：优先用扣完增量的 <see cref="MultiFiberRowUnit.DeductedAvg"/>；
        /// 为空（反序列化 / 直接构造的行）时退回 <c>Avg × Correct</c> 。
        /// </summary>
        private static decimal EffectiveAvg(MultiFiberRowUnit row)
            => row.DeductedAvg ?? row.Avg * row.Correct;

        /// <summary>
        /// 某个成分行**印到报告上**的回潮率（MR 栏 / 页脚汇总）。
        ///
        /// 双组分父行与纤维素父槽恒为 0，**刻意与 <see cref="EffectiveMoistureRegain"/> 不同** ——
        /// 那两个折算值只用来算，不上报告（MR 栏保持空白、页脚不多一条，
        /// 真正的门是 <see cref="IsMoistureRegainKnown"/>）。
        /// 别为了"一致"把这里改回 Effective：要让报告显示它，是产品决定，不是修 bug。
        /// </summary>
        private decimal DisplayedMoistureRegain(MultiFiberRowUnit row)
            => IsBicomponentFiber(row.Sum) || IsCellulosicParent(row.Sum) ? 0m : EffectiveMoistureRegain(row);

        /// <summary>
        /// 安全除法：除数为0时返回0，避免异常
        /// </summary>
        private static decimal SafeDivide(decimal numerator, decimal denominator)
        {
            return denominator == 0 ? 0 : numerator / denominator * 100;  // 返回百分比
        }

        /// <summary>
        /// Average 列的**除数** —— 这一行实际有几组试次（Trial#2 的称量 > 0 才算有第二组）。
        ///
        /// 原先三处恒 `/ 2`，于是"只称了一次"的行 Average 印出来正好是 Trial#1 的一半
        ///
        /// ⚠️ 会连带改变最终 Rate：Avg 同时是 Rate 的分子与分母（见 <see cref="CalculateRates"/>），
        /// 全体行同系数时约掉，只有除数不齐的记录会动。这是应有结果，不是副作用。
        /// </summary>
        private static decimal TrialDivisor(decimal gsmTrail1, decimal gsmTrail2)
            => gsmTrail1 > 0 && gsmTrail2 > 0 ? 2m : 1m;

        /// <summary>
        /// 获取纤维名称的缩写
        /// 规则：取首字母，或根据配置映射
        /// </summary>
        private static string GetFiberAbbreviation(string fiberName)
        {
            // 空名守卫。下面 `_ => fiberName[..1]` 对空串会抛 ArgumentOutOfRangeException，
            // 而这个方法是**在 Calculate 内部**被调用的（溶解组缩写拼接）——一抛就是整条记录算不出来。
            // 空名另由 adapter 的空行跳过挡在更外层，这里再兜一层：
            // 两条防线各自独立，谁先生效都不影响另一条。
            if (string.IsNullOrWhiteSpace(fiberName))
                return string.Empty;

            // 简单实现：取首字母
            // 需要从配置或数据库查询标准缩写
            return fiberName switch
            {
                "Cotton" => "C",
                "Polyester" => "T",
                "Spandex" => "E",
                "Nylon" => "N",
                "Wool" => "W",
                "Silk" => "S",
                "Linen" => "L",
                "Acrylic" => "A",
                _ => fiberName[..1].ToUpper()  // 默认取首字母
            };
        }

        /// <summary>
        /// 获取所有成分名称拼接
        /// </summary>
        /// <returns></returns>
        private string GetFiberQualitative()
        {
            var qualitative = Type switch
            {
                AnalysisType.Single => GetSingleFiberNames(),
                AnalysisType.Multiple => GetMultipleFiberNames(),
                _ => throw new NotSupportedException($"不支持的成分分析类型: {Type}")
            };
            return qualitative;
        }

        /// <summary>
        /// 单组分：每个样品一条 `{Sample}:{FiberName}`（如 `A-shell:Cotton`），条目之间**两个空格**。
        ///
        /// 单组分的一条记录里，几行是**同一种纤维的不同测点**（部位/大货样），所以定性栏要连
        /// 样品号一起列 —— 只写纤维名会把"哪个部位"丢掉，三行全变成 `Cotton`。
        /// **不按纤维名去重**（多组分那条才去重），同名纤维几个测点就列几条。
        /// 两个空格与 `<see cref="CalculateFormattedResults"/>` 的坐标同一套外观约定，别合并成一个。
        /// </summary>
        private string GetSingleFiberNames()
        {
            return string.Join("  ",
                _components
                    .OfType<SingleFiberComponent>()
                    .Select(c =>
                    {
                        // ISO 专用锦纶两条在定性栏里也印回原名（与 Test Result 同一口径）。
                        var name = FiberTokens.DisplayBaseName(c.FiberName);
                        return string.IsNullOrWhiteSpace(c.Sample)
                            ? name
                            : $"{c.Sample}:{name}";
                    }));
        }

        /// <summary>
        /// 多组分：从 _components 中提取所有纤维名称。cellulosic fibre 展开为子纤维名。
        /// </summary>
        /// <remarks>
        /// 定性名是一根纤维一次。去重必须放在两列合并之后。
        ///
        /// 比较器是 ordinal（<c>Distinct</c> 默认），与正文 <c>ExtractComponents</c> 的
        /// <c>GroupBy(Name)</c>、页脚 MR 汇总的 <c>DistinctBy</c> 同一套 —— **别改成大小写折叠**：
        /// 单这一处折叠会让"定性列把两条并了、正文却没并"。
        ///
        /// 顺序保持不变：溶解列在前、拆分列在后，去重保留首现。
        /// </remarks>
        private string GetMultipleFiberNames()
        {
            var dissolvedNames = _components
                .OfType<DissolvedFiberComponent>()
                .SelectMany(d => d.DissolutionUnits)
                .SelectMany(u => IsBicomponentFiber(u.FiberName) && u.BicomponentSubFibers.Count > 0
                    ? u.BicomponentSubFibers.Where(b => !string.IsNullOrWhiteSpace(b.FiberName)).Select(b => b.FiberName)
                    : (u.FiberName == "*cellulosic fibre" || u.FiberName == "*Regenerated cellulose fibre") && u.CellulosicSubFibers.Count > 0
                        ? u.CellulosicSubFibers.Where(s => !string.IsNullOrWhiteSpace(s.FiberName)).Select(s => s.FiberName)
                        : new[] { u.FiberName });

            var splittingNames = _components
                .OfType<SplittingFiberComponent>()
                .SelectMany(s => IsBicomponentFiber(s.FiberName) && s.BicomponentSubFibers.Count > 0
                    ? s.BicomponentSubFibers.Where(b => !string.IsNullOrWhiteSpace(b.FiberName)).Select(b => b.FiberName)
                    : (s.FiberName == "*cellulosic fibre" || s.FiberName == "*Regenerated cellulose fibre") && s.CellulosicSubFibers.Count > 0
                        ? s.CellulosicSubFibers.Where(c => !string.IsNullOrWhiteSpace(c.FiberName)).Select(c => c.FiberName)
                        : new[] { s.FiberName });

            // ISO 专用锦纶两条归一成原名，**排在 Distinct 之前**：
            // 与 `Nylon` 同时出现时不该在定性栏里占两个位（其它名字原样透传）。
            return string.Join("/", dissolvedNames.Concat(splittingNames)
                .Select(FiberTokens.DisplayBaseName)
                .Distinct());
        }

        /// <summary>
        /// 这一行是不是复组分行。判据与显微镜图名单共用 —— 见 <see cref="FiberRowSlot"/> 的类注释。
        /// </summary>
        private static bool IsBicomponentFiber(string name) =>
            FiberRowSlot.IsBicomponentSlot(name);

        /// <summary>
        /// 双组分父行的**总重**（逐试次）。
        ///
        /// 优先取**父行自己的称量值**。存量数据里父行有两种录法，这一个定义同时吃得下：
        ///   · 父重 = 两子之和（11 条，多为 07-20 那轮连测）—— 父行就是这份双组分的称样量；
        ///   · 父重 = 子行一（2 条，含真实记录 87.405.26.13233.01）—— 子行一是父重的副本。
        /// 原先一律取"子行一"，把第一种录法的父行算成了其中一份，外层百分比偏小。
        ///
        /// 父行为 0（3 条）或**小于残留**（数据错）时退化成两子行之和 —— 那是唯一还能自洽的取值。
        /// 非双组分行（子行数为 0）**原值返回**，逐字是改动前的行为。
        ///
        /// ⚠️ 这个值同时喂三处：外层百分比、括号内比例、母行的 MR 加权。改它 = 改这三处，
        /// 别再引入第二套"父行总重"的定义。
        /// </summary>
        private static (decimal Trail1, decimal Trail2) ResolveBicomponentParentGsm(
            float parentGsm1, float parentGsm2, IReadOnlyList<BicomponentSubFiber>? subs)
        {
            var trail1 = (decimal)parentGsm1;
            var trail2 = (decimal)parentGsm2;
            if (subs == null || subs.Count == 0) return (trail1, trail2);

            var (residueGsm1, residueGsm2) = ResidueGsm(subs);

            if (trail1 <= 0 || trail1 < residueGsm1) trail1 = subs.Sum(s => s.GSMTrail1);
            if (trail2 <= 0 || trail2 < residueGsm2) trail2 = subs.Sum(s => s.GSMTrail2);

            return (trail1, trail2);
        }

        /// <summary>
        /// 溶解组的**起始重**（逐试次）：填了 `originalGSM` 就用它，否则取组内首行。
        ///
        /// 首行本身也走 <see cref="ResolveBicomponentParentGsm"/> —— 组内首行可能就是
        /// 复合纤维父行，而父行常常没有自己的称量值（只录在两条子纤维上）。
        /// 取的是**父行总重**，不是"子纤维之和"：父行有值就用父行（绝大多数记录），
        /// 只有父行为 0 或小于残留时才退化成子行之"和"（那是该函数的兜底口径，见它的注释）。
        /// 2026-11-10 之前这里直接取 `groupUnits[0].GSMTrail1` 的裸值，于是一份「父行 0 +
        /// 子行有重」的记录起始重读成 0，`rateTrail` 被 `== 0` 守卫折成 0、整份 Rate 全 0，
        /// AATCC 的亚 5% 聚合再把空列表喂给 `.First()` 直接抛异常。
        ///
        /// 两个试次**各自 fallback**（与原逻辑同形）：Trial 1 没填不代表 Trial 2 也没填。
        /// </summary>
        private static (decimal Trail1, decimal Trail2) DissolvedGroupStartGsm(DissolvedFiberComponent d)
        {
            var first = d.DissolutionUnits?.FirstOrDefault();
            var resolved = first == null
                ? (Trail1: 0m, Trail2: 0m)
                : ResolveBicomponentParentGsm(first.GSMTrail1, first.GSMTrail2, first.BicomponentSubFibers);

            return (d.OriginalGSMTrail1 > 0 ? (decimal)d.OriginalGSMTrail1 : resolved.Trail1,
                    d.OriginalGSMTrail2 > 0 ? (decimal)d.OriginalGSMTrail2 : resolved.Trail2);
        }

        /// <summary>
        /// 残留那一份的湿重（逐试次）= **子行最后一个**。
        /// <see cref="ResolveBicomponentParentGsm"/> 与 <see cref="DecomposeBicomponent"/> 共用，
        /// 口径只此一处：与 <see cref="CalculateDissolvedUnits"/> 的"最后一行 own = 当前行自身，
        /// 前面的都是差值"同源。要换成"第一个是残留"是口径变更，不是修 bug。
        /// </summary>
        private static (decimal Trail1, decimal Trail2) ResidueGsm(IReadOnlyList<BicomponentSubFiber> subs)
            => (subs[^1].GSMTrail1, subs[^1].GSMTrail2);

        /// <summary>
        /// 把双组分父行拆成「残留 / 被溶解」两份，返回各自**折干后**的克重（两次称量已合并）。
        ///
        /// **残留 = 子行最后一个** —— 与 <see cref="CalculateDissolvedUnits"/> 的
        /// "最后一行 own = 当前行自身，前面的都是差值"是同一套口径；
        /// 被溶解 = 父行总重 − 残留（父行总重见 <see cref="ResolveBicomponentParentGsm"/>）。
        /// 各按**自己名字**的回潮率折干：干重 = 湿重 × (1 + MR/100)，与
        /// <see cref="CalculateRates"/> 的 `(1+MR)*Correct/100` 同源。
        ///
        /// 拆不出来时返回 (0, 0) 让调用方各自跳过 —— 绝不在数据错（父重小于残留）时硬猜一个比例。
        /// </summary>
        private (decimal ResidueDry, decimal DissolvedDry) DecomposeBicomponent(
            decimal parent1, decimal parent2, IReadOnlyList<BicomponentSubFiber>? subs)
        {
            if (subs == null || subs.Count < 2) return (0m, 0m);

            var residue = subs[^1];
            var (residueGsm1, residueGsm2) = ResidueGsm(subs);
            var dissolvedGsm1 = parent1 - residueGsm1;
            var dissolvedGsm2 = parent2 - residueGsm2;
            if (dissolvedGsm1 < 0 || dissolvedGsm2 < 0) return (0m, 0m);

            var residueMr = LookupMoistureRegain(residue.FiberName);
            var dissolvedMr = LookupMoistureRegain(subs[0].FiberName);

            var residueDry = (residueGsm1 + residueGsm2) * (1m + residueMr / 100m);
            var dissolvedDry = (dissolvedGsm1 + dissolvedGsm2) * (1m + dissolvedMr / 100m);
            return (residueDry, dissolvedDry);
        }

        /// <summary>
        /// Bicomponent/Biconstituent 格式化（括号内按占比**从大到小**，Y ≥ Z）：
        /// TestResult: "X% Polyester/Polyamide bicomponent (Y%Polyamide Z%Polyester)"
        /// Recommendation: "X% Bicomponent Fiber (Y%Polyamide Z%Polyester)"
        ///
        /// <para>
        /// 国标（<paramref name="useChineseNames"/>）在父名后面紧跟中文，形态与普通纤维一致。
        /// 中文必须拼在**这里** —— 父行整行由本方法从结构化数据重写，
        /// <c>FiberChineseName.Localize</c> 加上的中文会被整行盖掉。
        /// 括号里的子纤维也中文化，走报告口径（聚酯 / 聚酰胺）；非国标一个字不加。
        /// </para>
        /// </summary>
        private List<string> PostProcessBicomponent(List<string> results,
            List<CalculatedFiberResult> calculatedFiberResult, string format, bool useChineseNames)
        {
            var multi = calculatedFiberResult.OfType<MultiCalculatedFiberItem>().FirstOrDefault();
            if (multi?.MultiFiberRowUnits == null) return results;

            for (int i = 0; i < results.Count; i++)
            {
                var line = results[i];
                if (!line.Contains("Bicomponent Fiber") && !line.Contains("Biconstituent Fiber")) continue;

                var row = multi.MultiFiberRowUnits
                    .FirstOrDefault(r => IsBicomponentFiber(r.Sum));
                if (row == null || row.BicomponentSubFibers.Count != 2) continue;

                var subs = row.BicomponentSubFibers;
                var parentPct = line.Split('%')[0].Trim();
                var fullName = line.Contains("Bicomponent Fiber")
                    ? "Bicomponent Fiber" : "Biconstituent Fiber";
                var shortName = line.Contains("Bicomponent Fiber")
                    ? "bicomponent" : "biconstituent";

                var p1 = subs[0];
                var p2 = subs[1];
                var s1Name = p1.FiberName;
                var s2Name = p2.FiberName;

                // 父行**拆开**算 —— 括号里的比例 = 残留 / (残留 + 被溶解)。拆法见
                // ResidueGsm 与 DecomposeBicomponent，这里只说为什么不能只改一半。
                //
                // 改之前是「子行二折干 ÷ 子行一折干 ×100，再拿 100 去减」，结构上就是
                // 「子行二/子行一」—— 在"子行一 = 父重、子行二 = 残留"那种录法下**碰巧**等于「残留/父重」，所以能一直活着。
                // ⚠️ 只把分子换成真正的"被溶解"质量、分母留着不动，同一份 13233 会翻成
                // 0.5478/0.1077 = 508.4% 与 100−508.4 = −408.4% —— 分子分母必须一起换。
                var (residueDry, dissolvedDry) = DecomposeBicomponent(
                    row.GSMTrail1, row.GSMTrail2, subs);
                var dryTotal = residueDry + dissolvedDry;
                if (dryTotal == 0) continue;

                // 残留是**子行最后一个**（按位置定的，不认纤维名：13233 的残留是 Polyester，
                // 95955 那几条 Polyester 排前面的记录里残留反而是 Polyamide）。
                // 它在下面那串里占的一直是 s2 那一格 —— 变量名是历史包袱，名字与顺序一字不改。
                var residueShare = residueDry / dryTotal * 100m;

                string s1Pct, s2Pct;
                if (format == "F0")
                {
                    var s2Rounded = Math.Round(residueShare, MidpointRounding.AwayFromZero);
                    s2Pct = s2Rounded.ToString("F0");
                    s1Pct = (100m - s2Rounded).ToString("F0");
                }
                else
                {
                    s2Pct = residueShare.ToString("F1");
                    s1Pct = (100m - residueShare).ToString("F1");
                }

                // 括号内按**占比从大到小**印。
                // OrderByDescending 是稳定排序：两半相等时仍按 s1、s2 原顺序。
                // 父名前面那串 `Polyester/Polyamide bicomponent` 照旧（只在其后接中文）。
                var ordered = new[] { (Name: s1Name, Pct: s1Pct, Share: 100m - residueShare),
                                      (Name: s2Name, Pct: s2Pct, Share: residueShare) }
                    .OrderByDescending(x => x.Share)
                    .ToList();

                var inner = ordered
                    .Select(x => $"{x.Pct}%{(useChineseNames
                        ? FiberChineseName.LocalizeCompositeComponent(x.Name, _fiberChineseNames)
                        : x.Name)}")
                    .ToList();

                // 父行中文名是固定串，与括号里的组分、顺序都无关。
                var cn = useChineseNames ? FiberChineseName.CompositeFiberName : null;

                if (line.Contains("Biconstituent Fiber"))
                    results[i] = $"{parentPct}% {fullName}{cn} ({string.Join(" ", inner)})";
                else
                    results[i] = $"{parentPct}% {s1Name}/{s2Name} {shortName}{cn} ({string.Join(" ", inner)})";
            }

            return results;
        }

        /// <summary>
        /// 溶剂计算逻辑
        /// </summary>
        /// <param name="qualitative"></param>
        /// <returns></returns>
        private static string ReagentCalculateMethod(string qualitative)
        {
            if (string.IsNullOrWhiteSpace(qualitative)) return string.Empty;

            var rules = new (string Reagent, string[] Keywords)[]
            {
                ("NaClO",        new[]{"Wool","Alpaca","Mohair","Rabbit hair","Cashmere","Camel","Yak","Silk","Horse hair","Tussah","Tussah silk"}),
                ("20%HCl",       new[]{"Polyamide","Nylon","Vina","Vinylon","Vinylal"}),
                ("DMF",          new[]{"Acrylic","Modacrylic","Spandex","Elastane"}),
                ("59.5%H2SO4",   new[]{"Rayon","Viscose","Modal","Lyocell","Cupro"}),
                ("70%H2SO4",     new[]{"Cotton","Linen","Hemp","Ramie","Jute","Paper","Paper yarn","Kapok","Abaca"}),
                ("98%H2SO4",     new[]{"Polyester","Elastomultiester","Rubber","Elastodiene"}),
                ("Acetone",      new[]{"Acetate","Triacetate"})
            };

            var fibers = qualitative.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var matched = new HashSet<string>();

            foreach (var fiber in fibers)
            {
                var trimmed = fiber.Trim();
                foreach (var (reagent, keywords) in rules)
                {
                    if (keywords.Any(k => trimmed.Contains(k, StringComparison.OrdinalIgnoreCase)))
                        matched.Add(reagent);
                }
            }

            return string.Join(", ", matched);
        }


        /*------------------------------------------设备选型逻辑--------------------------------------------------------------------------*/

        // 设备编码常量（对应 Excel L23/O23/R23/L24/O24 —— 五格对五台）
        // 显微镜设备串统一为 `Microscope: SFL-NGB-EQP-XXX`（冒号后带空格 + 设备号用连字符）。
        // 纯报告外观一致性，不涉及模板匹配 —— 模板与已生成 docx 里 `SFL` 均 0 命中。
        //
        // 纤维素 / 再生纤维素父槽另追加一台 268：
        // 排在 Equipment 整串的末位（见适配器）。
        private const string MICROSCOPE = "Microscope: SFL-NGB-EQP-280";
        private const string MICROSCOPE_CELLULOSIC = "Microscope: SFL-NGB-EQP-268";
        private const string OVEN = "Oven:SFL-NGB-EQP-164";
        private const string BALANCE = "Balance:SFL-NGB-EQP-061";
        private const string WATER_BATH = "Water bath:SFL-NGB-EQP-046";
        private const string SHAKER = "Shaker:SFL-NGB-EQP-052";

        // Shaker 触发纤维（**含有**其中任一时需化学溶解）
        // ISO 专用锦纶两条（fiber_database 里 Iso 列 6.25 的条目）与 Nylon / Polyamide 同一根纤维，
        // 两张表都是精确 Contains，不补就会漏摇床 / 漏水浴。
        private static readonly HashSet<string> ShakerTriggerFibers = new(StringComparer.OrdinalIgnoreCase)
        {
            "nylon", "polyamide", "nylon (iso 6.25%)", "polyamide (iso 6.25%)", "wool"
        };

        // P130 规则：Polyester 前不允许的纤维
        private static readonly HashSet<string> ProhibitedBeforePolyester = new(StringComparer.OrdinalIgnoreCase)
        {
            "nylon", "polyamide", "nylon (iso 6.25%)", "polyamide (iso 6.25%)", "wool", "silk", "acetate"
        };

        /// <summary>
        /// 设备选型主入口（对应 Excel L23/O23/R23/L24/O24）。
        ///
        /// <para>
        /// 判据是**分析类型**，不是纤维条数：单组分是定性鉴别报告，只给鉴别设备（显微镜）；
        /// 多组分是定量报告，才给烘箱（O23）/天平（R23）/水浴（L24）/摇床（O24）
        /// —— 后四项都服务于"拆分、溶解、烘干后称量"，单组分不称量故不给。
        /// </para>
        /// <para>
        /// ⚠️ 原先这里传的是 <c>orderedFiberNames.Count</c>，形参名还叫 <c>componentCount</c>
        /// —— 名字本身就是错的，已连同该参数一起删除。**别再按"条数"重新引入**：
        /// 单组分记录也可以列多条单纤维（真实记录 87.405.26.12312.01 = Modal + Silk 两条），
        /// 多组分记录也可能只列一条 —— 条数区分不出分析类型，两个方向都会判错。
        /// </para>
        /// </summary>
        private EquipmentSelection SelectEquipment(AnalysisType analysisType, List<string> orderedFiberNames)
        {
            var isMultiple = analysisType == AnalysisType.Multiple;

            return new EquipmentSelection
            {
                // L23 显微镜是**定性鉴别**必用设备 —— 单组分报告同样是一份鉴别报告
                // （FZ/T 01057.3 显微法、ISO/TR 11827 §7.1.1、AATCC TM20 都以显微法为起点），
                // 所以门槛是"有纤维"，**不是**"多组分"。与下面四项刻意不同闸。
                Microscope = orderedFiberNames.Count > 0 ? MICROSCOPE : string.Empty,        // L23
                Oven = isMultiple ? OVEN : string.Empty,                                     // O23
                Balance = isMultiple ? BALANCE : string.Empty,                               // R23
                WaterBath = isMultiple ? SelectWaterBath(orderedFiberNames) : string.Empty,  // L24
                Shaker = isMultiple ? SelectShaker(orderedFiberNames) : string.Empty,        // O24
                // 纤维素 / 再生纤维素父槽 → 末位再挂一台显微镜。
                // 判据只看**父槽字面量本身**（GetOrderedFiberNames 不下钻子层），
                // 与是否多组分无关 —— 老实现也是这么判的。
                MicroscopeCellulosic = HasCellulosicParentSlot(orderedFiberNames)
                    ? MICROSCOPE_CELLULOSIC
                    : string.Empty
            };
        }

        /// <summary>
        /// 列表里有没有纤维素 / 再生纤维素父槽字面量 —— 决定末位那台 268 加不加。
        /// 精确等值、忽略大小写与首尾空白；**不下钻子纤维**（子层里有个 Cotton 不算）。
        /// </summary>
        private static bool HasCellulosicParentSlot(List<string> orderedFiberNames)
            => orderedFiberNames.Any(f =>
                string.Equals(f.Trim(), "*cellulosic fibre", StringComparison.OrdinalIgnoreCase)
                || string.Equals(f.Trim(), "*Regenerated cellulose fibre", StringComparison.OrdinalIgnoreCase));

        /// <summary>L24 — 水浴设备选择（P130/P131 规则）</summary>
        private string SelectWaterBath(List<string> fibers)
        {
            if (fibers.Count < 2) return string.Empty;

            // P130: 任何相邻对中后者为 polyester 且前者非禁止纤维 → 水浴（优先）
            for (int i = 1; i < fibers.Count; i++)
            {
                if (fibers[i].Equals("polyester", StringComparison.OrdinalIgnoreCase)
                    && !ProhibitedBeforePolyester.Contains(fibers[i - 1]))
                {
                    return WATER_BATH;
                }
            }

            // P131: 任何相邻对中前者为丙烯腈类、后者够格当它的合作方 → 水浴（回退）
            // 这里原先是第三处裸字面量 `f == "acrylic"`，与 ISO -12 / GB .12 两处本属同一语义。
            // 不收编的话，Modacrylic 的方法栏会印 DMF 法（该分部试剂就是 DMF、需要水浴），
            // 设备栏却不给水浴 —— 方法栏与设备栏自相矛盾。三处一起改。
            //
            // 后位判据与那两处**同一条**：方法栏拿不到 -12 时设备栏就不该给水浴（谓词自带 Trim、
            // 空串落空，原先的 IsNullOrWhiteSpace 守卫被它吸收）。
            for (int i = 1; i < fibers.Count; i++)
            {
                if (FiberTokens.IsAcrylicType(fibers[i - 1])
                    && FiberTokens.IsIso1833_12OtherFibre(fibers[i]))
                {
                    return WATER_BATH;
                }
            }

            return string.Empty;
        }

        /// <summary>O24 — 振荡器/化学溶解设备选择</summary>
        private string SelectShaker(List<string> fibers)
        {
            // 只有一种纤维就没有可溶解掉的对象 —— 这道守卫是规则本身需要的，
            // 与拆掉的那道"条数闸"不是一回事（那道管单组分 vs 多组分），别一起删。
            if (fibers.Count < 2) return string.Empty;

            // 含 nylon/polyamide/wool **任一**、且有 ≥2 成分 → Shaker。
            // ⚠️ 只在**父槽层**的扁平列表里找，不下钻子纤维（CellulosicSub / BicomponentSub）。
            // 一条 `Biconstituent Fiber` 就算子纤维里有 Nylon 也不算触发 —— 与
            // GetOrderedFiberSlots「不下钻子层」的既有权衡一致（下钻会同时打乱水浴的相邻对判定）。
            if (fibers.Any(f => ShakerTriggerFibers.Contains(f)))
                return SHAKER;

            return string.Empty;
        }

        /// <summary>
        /// 从上到下提取所有纤维名称的有序列表
        /// 多组分：拆分列（按 SplittingOrder）→ 溶解列（每组按 DissolutionStep）
        /// </summary>
        private List<string> GetOrderedFiberNames()
        {
            if (Type == AnalysisType.Single)
            {
                return Components.OfType<SingleFiberComponent>()
                    .Select(c => c.FiberName)
                    .ToList();
            }

            var names = new List<string>();

            // 拆分列先
            foreach (var s in Components.OfType<SplittingFiberComponent>().OrderBy(s => s.SplittingOrder))
            {
                names.Add(s.FiberName);
            }

            // 溶解列后（每组按步骤排序）
            foreach (var d in Components.OfType<DissolvedFiberComponent>())
            {
                foreach (var unit in d.DissolutionUnits.OrderBy(u => u.DissolutionStep))
                {
                    names.Add(unit.FiberName);
                }
            }

            return names;
        }

        /// <summary>
        /// 燃烧法专用名单 —— 与 <see cref="GetOrderedFiberNames"/> **同一套遍历与排序键**
        /// （拆分列按 <see cref="SplittingFiberComponent.SplittingOrder"/> 在前，
        /// 溶解列按 <see cref="MultiDissolvedUnit.DissolutionStep"/> 在后），
        /// 唯一多出来的一步是：**复组分行下钻到那两个组分子纤维**。
        ///
        /// <para>
        /// 为什么只下钻复组分：`Bicomponent Fiber` / `Biconstituent Fiber` 是占位名，
        /// ISO/TR 11827 表 A.1 里没有这两行；真实成分是它下面那两个子纤维
        /// （涤纶 + 锦纶），气味各不同，所以必须拆开印。
        /// 真实期 19 + 56 条记录在本批之前这条成分被静默丢弃。
        /// </para>
        ///
        /// <para>
        /// 为什么**不**下钻 `*cellulosic fibre` 父槽：那三个父槽名在表 A.1 里就对应
        /// Burnt paper，子纤维也全是纤维素 —— 展开只是把同一句话再印几遍。
        /// </para>
        ///
        /// <para>
        /// 闸门与显微镜图名单、结果表同源（<see cref="FiberRowSlot.IsBicomponentSlot"/> +
        /// 恰好 2 条 + 至少一条有称量值）：残留在**普通行**上的子纤维（改成分没清子行 /
        /// 回填老草稿）不该凭空印出气味。不下钻的名字由 <see cref="BurningOdour"/> 自然丢弃。
        /// </para>
        /// </summary>
        private List<string> GetOrderedFiberNamesForBurning()
        {
            // 单组分没有拆分/溶解列，也就没有子纤维
            if (Type == AnalysisType.Single)
                return GetOrderedFiberNames().Select(FiberTokens.DisplayBaseName).ToList();

            var names = new List<string>();

            // 拆分列先、溶解列后 —— 与 GetOrderedFiberNames 用**同一组 OrderBy 键**
            foreach (var s in Components.OfType<SplittingFiberComponent>().OrderBy(s => s.SplittingOrder))
            {
                names.AddRange(ExpandForBurning(s.FiberName, s.BicomponentSubFibers));
            }

            foreach (var d in Components.OfType<DissolvedFiberComponent>())
            {
                foreach (var unit in d.DissolutionUnits.OrderBy(u => u.DissolutionStep))
                {
                    names.AddRange(ExpandForBurning(unit.FiberName, unit.BicomponentSubFibers));
                }
            }

            // ISO 专用锦纶两条 → 原名再交给 BurningOdour（表里只有 Nylon / Polyamide 两条）。
            return names.Select(FiberTokens.DisplayBaseName).ToList();
        }

        /// <summary>
        /// 复组分行 → 两个子纤维名；其余情况原值返回（见 <see cref="GetOrderedFiberNamesForBurning"/>）。
        /// 子行的 GSMTrail 是 decimal、父行的 float，这里只做大于 0 的判定，不参与计算。
        /// </summary>
        private static IEnumerable<string> ExpandForBurning(string name, List<BicomponentSubFiber> subFibers)
        {
            if (FiberRowSlot.IsBicomponentSlot(name) && subFibers is { Count: 2 }
                && subFibers.Any(s => s.GSMTrail1 > 0 || s.GSMTrail2 > 0))
            {
                return subFibers
                    .Where(s => !string.IsNullOrWhiteSpace(s.FiberName))
                    .Select(s => s.FiberName);
            }

            return new[] { name };
        }

        /// <summary>
        /// 槽位通道。**名字与顺序的唯一真源仍是 <see cref="GetOrderedFiberNames"/>**，
        /// 这里只按同样的序遍历第二遍、把每个槽的 CellulosicSubFibers 取出来。
        ///
        /// 这样切分是为了把分歧面压到最小：名字和顺序不可能是"两份各自算的"，
        /// 只可能是"子纤维挂错了槽"。长度对不上会**抛**（见下面的守卫），不会静默错配
        /// —— 错配的表现是亚麻配到了别的纤维上，报告上看不出来。
        ///
        /// **只展开 cellulosic 子纤维，不展开 bicomponent 子纤维**（刻意，别顺手加）。
        /// Bicomponent Fiber 在报告上是**一个成分行**、百分比在行内拆
        /// （见 PostProcessBicomponent）：它的两个子纤维是同一根物理纤维的两个组成部分，
        /// 不是两个并列成分。展开会让成分数从 1 变 2，凭空翻掉一批记录的三元法分支，
        /// 而槽位通道的实测动机（亚麻 18 条）与它无关。
        ///
        /// 展开还有一层前提：**父槽必须是分组父槽**（见 <see cref="BuildSlot"/>）。
        /// </summary>
        private List<FiberSlot> GetOrderedFiberSlots()
        {
            var names = GetOrderedFiberNames();

            // 单组分没有拆分/溶解列，也就没有子纤维
            if (Type == AnalysisType.Single)
                return names.Select(FiberSlot.Leaf).ToList();

            var slots = new List<FiberSlot>();

            // 拆分列先、溶解列后 —— 与 GetOrderedFiberNames 用**同一组 OrderBy 键**
            foreach (var s in Components.OfType<SplittingFiberComponent>().OrderBy(s => s.SplittingOrder))
            {
                slots.Add(BuildSlot(s.FiberName, s.CellulosicSubFibers));
            }

            foreach (var d in Components.OfType<DissolvedFiberComponent>())
            {
                foreach (var unit in d.DissolutionUnits.OrderBy(u => u.DissolutionStep))
                {
                    slots.Add(BuildSlot(unit.FiberName, unit.CellulosicSubFibers));
                }
            }

            // 守卫：两个序列同源同长。不等只可能是有人改了 GetOrderedFiberNames 的遍历而没同步这里
            // —— 直接抛，不要带着错位的子纤维继续算。
            if (slots.Count != names.Count)
            {
                throw new InvalidOperationException(
                    $"槽位通道与 GetOrderedFiberNames() 长度不一致（{slots.Count} vs {names.Count}）：" +
                    "两处遍历必须同步维护，见 GetOrderedFiberSlots 的注释。");
            }

            return slots;
        }

        /// <summary>
        /// **只溶解段**的槽位 —— 方法链里「定量分部」（配对 / 三元分支）的唯一成分来源。
        ///
        /// <para>
        /// **拆分成分不参与配对**。手工拆分没有对应的化学定量分部，
        /// 只写在 1833-1 的 Annex B（通则，由 <c>needsGeneralPart</c> 负责）。
        /// 于是纯拆分记录定量成分为 0 → 不派生任何定量分部；混合记录只用溶解段的成分配对。
        /// </para>
        ///
        /// <para>
        /// 遍历与排序键和 <see cref="GetOrderedFiberSlots"/> 的溶解段**逐字一致**
        /// （按 <see cref="MultiDissolvedUnit.DissolutionStep"/>），不做空白过滤 ——
        /// 纯溶解记录的这次传参与旧行为完全重合，输出零漂移。
        /// 单组分没有溶解列，返回空表（单组分本就不派生定量分部）。
        /// </para>
        /// </summary>
        private List<FiberSlot> GetDissolvedFiberSlots()
        {
            var slots = new List<FiberSlot>();

            if (Type == AnalysisType.Single) return slots;

            foreach (var d in Components.OfType<DissolvedFiberComponent>())
            {
                foreach (var unit in d.DissolutionUnits.OrderBy(u => u.DissolutionStep))
                {
                    slots.Add(BuildSlot(unit.FiberName, unit.CellulosicSubFibers));
                }
            }

            return slots;
        }

        /// <summary>
        /// 子纤维名取全的槽；没有（或全是空白）就退化成叶子槽。
        ///
        /// 空白过滤与 <see cref="GetMultipleFiberNames"/> 同一口径（前端会提交空行）。
        /// 这里**不做 Trim** —— 规则表的谓词自带 Trim()，多一层反而让"配对用的名字"
        /// 与"报告上印的名字"不一致。
        ///
        /// **只有分组父槽才展开**（计数口径：父槽不单列、被其子纤维 1 换 N）。
        /// 别的槽挂子纤维是录入错位 —— 实测 87.405.26.46546.01 把 cotton/linen
        /// 挂在 Polyamide 行上，展开它等于凭空造出两个成分、把成分数抬到 3 触发三元法早退，
        /// 挤掉真实的 ISO1833-7:2017。修法是**不展开** —— 这条记录的输出就此回到与展开前逐字同值。
        ///
        /// **刻意不抛异常**：那条记录今天算得出来、报告能出；抛出去会让它在生产里直接报错，
        /// 而它的问题（子纤维挂错槽）该由前端的录入侧去修，不该在这里拦住整张单。
        /// </summary>
        private static FiberSlot BuildSlot(string name, List<CellulosicSubFiber> subFibers)
        {
            if (!FiberTokens.IsCellulosicGroupParent(name))
                return FiberSlot.Leaf(name);

            var subs = subFibers
                .Where(x => !string.IsNullOrWhiteSpace(x.FiberName))
                .Select(x => x.FiberName)
                .ToList();

            return subs.Count > 0 ? new FiberSlot(name, subs) : FiberSlot.Leaf(name);
        }
    }
}
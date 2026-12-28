using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxMigration;
using NX_lims_Softlines_Command_System.src.Domain.Share.Enums;
using NX_lims_Softlines_Command_System.src.Infrastructure.Data.Persistence;
using HostContracts = OdmNx.Host.Application.Contracts;
using HostEnums = OdmNx.Host.Domain.Enums;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Migration
{
    /// <summary>
    /// 旧数据库 → ODM-NX Host 中性主数据导入请求的 Shell 映射器。
    /// 只迁移基础主数据（参数定义、测试项、标准/标准族、买家/套餐），
    /// 不转换旧 Formula/ParamRule/ConditionPattern；新规则由 Host 原生配置链路编写发布。
    /// </summary>
    internal sealed class LegacyToHostConfigurationMapper
    {
        private static readonly JsonSerializerOptions LegacyJsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly dbContext _db;

        public LegacyToHostConfigurationMapper(dbContext db)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
        }

        /// <summary>读取旧库并构造 Host 中性主数据导入请求；映射差异写入 Issues。</summary>
        public async Task<LegacyMappingResult> BuildAsync(CancellationToken cancellationToken = default)
        {
            var issues = new List<LegacyMigrationIssue>();
            var paramDefinitions = new Dictionary<string, HostContracts.ImportParamDefinition>(
                StringComparer.OrdinalIgnoreCase);
            var paramTypes = new Dictionary<string, HostEnums.ParamValueType>(
                StringComparer.OrdinalIgnoreCase);

            var items = await _db.BasicItems.AsNoTracking().ToListAsync(cancellationToken);
            var standards = await _db.BasicStandards.AsNoTracking().ToListAsync(cancellationToken);
            var families = await _db.BasicStandardFamilies.AsNoTracking().ToListAsync(cancellationToken);
            var buyers = await _db.BasicBuyers.AsNoTracking().ToListAsync(cancellationToken);
            var menus = await _db.BasicBuyerMenus.AsNoTracking().ToListAsync(cancellationToken);
            var menuItems = await _db.BasicMenuItems.AsNoTracking().ToListAsync(cancellationToken);
            var structures = await _db.BasicParamStructures.AsNoTracking().ToListAsync(cancellationToken);
            var structureFamilies = await _db.ParamsturctureStandardfamilies.AsNoTracking().ToListAsync(cancellationToken);

            // 第一遍：收集参数定义与 ParamStructure 贡献。
            var itemParamDefinitions = new Dictionary<string, List<LegacyParamRequireDto>>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var parsed = DeserializeParamRequirements(item.ParamRequireDenfinition, item.IdItem, issues);
                itemParamDefinitions[item.IdItem.Trim()] = parsed;
                foreach (var definition in parsed)
                {
                    var type = EnsureParamDefinition(
                        paramDefinitions,
                        paramTypes,
                        definition.ParamName,
                        definition.ParamTypeName,
                        issues);
                    if (!string.IsNullOrWhiteSpace(definition.UniversalDefault))
                        _ = ConvertLegacyDefault(definition.UniversalDefault, type, definition.ParamName, issues);
                }
            }

            var structuredContributions = new Dictionary<string, List<HostContracts.ImportParameterContribution>>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var structure in structures)
            {
                var schema = DeserializeSchema(structure.Schema, structure.ParamStructureId, issues);

                if (!string.IsNullOrWhiteSpace(structure.AllowedValue))
                {
                    AddIssue(
                        issues,
                        "LEGACY_ALLOWED_VALUE_UNMAPPED",
                        $"ParamStructure '{structure.ParamStructureId}' 的 AllowedValue 未自动展开到全局 ParamDefinition 约束。",
                        structure.ParamStructureId);
                }

                if (schema?.RequiredParam is not null)
                {
                    EnsureParamDefinition(
                        paramDefinitions,
                        paramTypes,
                        schema.RequiredParam.Name,
                        schema.RequiredParam.ValueTypeName,
                        issues,
                        schema.RequiredParam.Description);
                }
                else if (!string.IsNullOrWhiteSpace(structure.ParamName))
                {
                    EnsureParamDefinition(paramDefinitions, paramTypes, structure.ParamName, null, issues);
                }

                var requiredInputs = (schema?.ConditionRequirements ?? new List<LegacyConditionRequirementDto>())
                    .Select(requirement => requirement.FieldName?.Trim())
                    .Where(name => !string.IsNullOrWhiteSpace(name))
                    .Select(name => name!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                var contributionParamName = schema?.RequiredParam?.Name ?? structure.ParamName;
                if (!string.IsNullOrWhiteSpace(contributionParamName))
                {
                    var structureId = structure.ParamStructureId.Trim();
                    structuredContributions[structureId] = new List<HostContracts.ImportParameterContribution>
                    {
                        new(
                            contributionParamName.Trim(),
                            IsDefaultProducer: true,
                            Priority: null,
                            RequiredInputs: requiredInputs,
                            IsSealed: false,
                            IsEligibleAsCondition: structure.IsEligibleAsCondition)
                    };
                }
            }

            // TestItem 映射。
            var importItems = new List<HostContracts.ImportTestItem>();
            foreach (var item in items)
            {
                var id = item.IdItem?.Trim();
                if (string.IsNullOrWhiteSpace(id))
                {
                    AddIssue(issues, "LEGACY_TEST_ITEM_ID_EMPTY", "旧 TestItem 缺少 IdItem，已跳过。", item.IdItem);
                    continue;
                }

                var group = MapTestGroup(item.TestGroup, id, issues);
                var status = MapTestItemStatus(item.Status, id, issues);
                var requirements = new List<HostContracts.ImportTestItemRequirement>();

                if (itemParamDefinitions.TryGetValue(id, out var legacyRequirements))
                {
                    foreach (var legacy in legacyRequirements)
                    {
                        var paramName = legacy.ParamName?.Trim();
                        if (string.IsNullOrWhiteSpace(paramName))
                            continue;

                        var type = EnsureParamDefinition(
                            paramDefinitions,
                            paramTypes,
                            paramName,
                            legacy.ParamTypeName,
                            issues);
                        var defaultValue = ConvertLegacyDefault(
                            legacy.UniversalDefault,
                            type,
                            paramName,
                            issues);
                        var hasDefault = !string.IsNullOrWhiteSpace(legacy.UniversalDefault);
                        var missingPolicy = hasDefault
                            ? HostEnums.RequirementMissingPolicy.UseDefault
                            : HostEnums.RequirementMissingPolicy.RequireInput;

                        if (legacy.StandardDefaults is { Count: > 0 })
                        {
                            AddIssue(
                                issues,
                                "LEGACY_STANDARD_SPECIFIC_DEFAULT_UNMAPPED",
                                $"参数 '{paramName}' 存在按 StandardType 声明的默认值；新需求模型当前只保留单一默认值/通用默认值。",
                                $"{id}/{paramName}");
                        }

                        requirements.Add(new HostContracts.ImportTestItemRequirement(
                            paramName,
                            legacy.IsRequired,
                            missingPolicy,
                            hasDefault ? defaultValue : null,
                            IsEligibleAsCondition: true));
                    }
                }

                var groups = requirements.Count == 0
                    ? Array.Empty<HostContracts.ImportRequirementGroup>()
                    : new[]
                    {
                        new HostContracts.ImportRequirementGroup(
                            "Base",
                            Requirements: requirements)
                    };

                importItems.Add(new HostContracts.ImportTestItem(
                    id,
                    string.IsNullOrWhiteSpace(item.ItemNameEn) ? id : item.ItemNameEn.Trim(),
                    string.IsNullOrWhiteSpace(item.ItemNameChn) ? item.ItemNameEn?.Trim() ?? id : item.ItemNameChn.Trim(),
                    item.Description,
                    group,
                    item.IsFeasible,
                    status,
                    groups));
            }

            // 标准族映射与结构贡献。
            var familyContributions = new Dictionary<string, List<HostContracts.ImportParameterContribution>>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var association in structureFamilies)
            {
                var structureId = association.ParamStructureId?.Trim();
                var familyId = association.IdStandardFamily?.Trim();
                if (string.IsNullOrWhiteSpace(structureId) || string.IsNullOrWhiteSpace(familyId))
                    continue;

                if (!structuredContributions.TryGetValue(structureId, out var contributions))
                    continue;

                if (!familyContributions.TryGetValue(familyId, out var list))
                {
                    list = new List<HostContracts.ImportParameterContribution>();
                    familyContributions[familyId] = list;
                }

                foreach (var contribution in contributions)
                {
                    if (!list.Any(existing => string.Equals(
                            existing.ParamName,
                            contribution.ParamName,
                            StringComparison.OrdinalIgnoreCase)))
                    {
                        list.Add(contribution);
                    }
                }
            }

            var importFamilies = new Dictionary<string, HostContracts.ImportStandardFamily>(
                StringComparer.OrdinalIgnoreCase);
            foreach (var family in families)
            {
                var id = family.IdStandardFamily?.Trim();
                if (string.IsNullOrWhiteSpace(id))
                {
                    AddIssue(issues, "LEGACY_STANDARD_FAMILY_ID_EMPTY", "旧 StandardFamily 缺少 Id，已跳过。", family.IdStandardFamily);
                    continue;
                }

                if (importFamilies.ContainsKey(id))
                {
                    AddIssue(issues, "LEGACY_DUPLICATE_ID", $"旧 StandardFamily 在 Host 规范化后出现重复 ID '{id}'，重复记录已跳过。", id);
                    continue;
                }

                familyContributions.TryGetValue(id, out var contributions);
                importFamilies[id] = new HostContracts.ImportStandardFamily(
                    id,
                    string.IsNullOrWhiteSpace(family.StandardFamilyCode) ? id : family.StandardFamilyCode.Trim(),
                    Description: $"Legacy version {family.Version}, effective {family.EffectiveDate:O}",
                    RuleSetRef: null,
                    Status: HostEnums.ScopeStatus.Active,
                    Contributions: contributions?.ToArray() ?? Array.Empty<HostContracts.ImportParameterContribution>());
            }

            var importStandards = new List<HostContracts.ImportStandard>();
            foreach (var standard in standards)
            {
                var id = standard.IdStandard?.Trim();
                if (string.IsNullOrWhiteSpace(id))
                {
                    AddIssue(issues, "LEGACY_STANDARD_ID_EMPTY", "旧 Standard 缺少 IdStandard，已跳过。", standard.IdStandard);
                    continue;
                }

                var familyId = standard.StandardFamilyCodeId?.Trim();
                if (!string.IsNullOrWhiteSpace(familyId) && !importFamilies.ContainsKey(familyId))
                {
                    importFamilies[familyId] = new HostContracts.ImportStandardFamily(
                        familyId,
                        familyId,
                        Description: "Legacy standard family referenced by Standard but missing in BasicStandardFamily.",
                        Status: HostEnums.ScopeStatus.Active);
                    AddIssue(
                        issues,
                        "LEGACY_STANDARD_FAMILY_STUB",
                        $"标准 '{id}' 引用了未在 BasicStandardFamily 中出现的标准族 '{familyId}'，已创建占位族。",
                        familyId);
                }

                var name = !string.IsNullOrWhiteSpace(standard.StandardCodeNameEn)
                    ? standard.StandardCodeNameEn.Trim()
                    : !string.IsNullOrWhiteSpace(standard.StandardCode)
                        ? standard.StandardCode.Trim()
                        : id;
                var standardCode = string.IsNullOrWhiteSpace(standard.StandardCode)
                    ? id
                    : standard.StandardCode.Trim();
                importStandards.Add(new HostContracts.ImportStandard(
                    id,
                    name,
                    standardCode,
                    string.IsNullOrWhiteSpace(familyId) ? null : familyId,
                    Description: standard.StandardCodeNameChn,
                    Status: MapScopeStatus(standard.Status, id, issues)));
            }

            // 买家/套餐/菜单项映射；旧规则不迁移。
            var importBuyers = new Dictionary<string, HostContracts.ImportBuyer>(StringComparer.OrdinalIgnoreCase);
            foreach (var buyer in buyers)
            {
                var id = buyer.BuyerCode?.Trim();
                if (string.IsNullOrWhiteSpace(id))
                {
                    AddIssue(issues, "LEGACY_BUYER_ID_EMPTY", "旧 Buyer 缺少 BuyerCode，已跳过。", buyer.BuyerCode);
                    continue;
                }

                if (importBuyers.ContainsKey(id))
                {
                    AddIssue(issues, "LEGACY_DUPLICATE_ID", $"旧 Buyer 在 Host 规范化后出现重复 ID '{id}'，重复记录已跳过。", id);
                    continue;
                }

                if (buyer.IsIndividualTraveler != 0)
                {
                    AddIssue(
                        issues,
                        "LEGACY_BUYER_INDIVIDUAL_TRAVELER_UNMAPPED",
                        $"买家 '{id}' 的 IsIndividualTraveler=true（旧逻辑跳过买家覆盖）在新 Buyer 模型中没有对应字段。",
                        id);
                }

                var buyerMenus = menus
                    .Where(menu => string.Equals(menu.BuyerCode?.Trim(), id, StringComparison.OrdinalIgnoreCase))
                    .ToList();
                var packages = new List<HostContracts.ImportBuyerPackage>();
                foreach (var menu in buyerMenus)
                {
                    var packageId = menu.MenuId?.Trim();
                    if (string.IsNullOrWhiteSpace(packageId))
                    {
                        AddIssue(issues, "LEGACY_MENU_ID_EMPTY", $"买家 '{id}' 存在缺少 MenuId 的菜单，已跳过。", id);
                        continue;
                    }

                    var lines = new List<HostContracts.ImportPackageLine>();
                    foreach (var menuItem in menuItems.Where(item =>
                                 string.Equals(item.MenuId?.Trim(), packageId, StringComparison.OrdinalIgnoreCase)))
                    {
                        var testItemId = menuItem.TestItemId?.Trim();
                        var standardId = menuItem.StandardId?.Trim();
                        if (string.IsNullOrWhiteSpace(testItemId) && string.IsNullOrWhiteSpace(standardId))
                        {
                            AddIssue(
                                issues,
                                "LEGACY_MENU_ITEM_TARGET_EMPTY",
                                $"菜单 '{packageId}' 的菜单项没有 TestItemId/StandardId，已跳过。",
                                menuItem.Id.ToString());
                            continue;
                        }

                        if (!string.IsNullOrWhiteSpace(menuItem.Requirement))
                        {
                            AddIssue(
                                issues,
                                "LEGACY_MENU_ITEM_REQUIREMENT_UNMAPPED",
                                $"菜单 '{packageId}' 菜单项的 Requirement 限值未自动转换：{menuItem.Requirement}",
                                menuItem.Id.ToString());
                        }

                        if (!string.IsNullOrWhiteSpace(menuItem.BuyerOwnName) ||
                            !string.IsNullOrWhiteSpace(menuItem.BuyerModifiedTestItem) ||
                            !string.IsNullOrWhiteSpace(menuItem.BuyerModifiedTestMethod) ||
                            !string.IsNullOrWhiteSpace(menuItem.BuyerModifiedGroup))
                        {
                            AddIssue(
                                issues,
                                "LEGACY_MENU_ITEM_BUYER_MODIFIED_FIELDS",
                                $"菜单 '{packageId}' 菜单项的买家自定义名称/分组字段仅保留部分描述，未生成独立 Host 字段。",
                                menuItem.Id.ToString());
                        }

                        lines.Add(new HostContracts.ImportPackageLine(
                            menuItem.Id.ToString(),
                            string.IsNullOrWhiteSpace(testItemId) ? null : testItemId,
                            StandardFamilyId: null,
                            StandardId: string.IsNullOrWhiteSpace(standardId) ? null : standardId,
                            RuleSetRef: null,
                            Priority: null,
                            IsDefault: false,
                            Description: menuItem.BuyerOwnName ?? menuItem.BuyerModifiedGroup));
                    }

                    packages.Add(new HostContracts.ImportBuyerPackage(
                        packageId,
                        menu.MenuName,
                        menu.MenuId,
                        Version: "1.0",
                        Status: MapScopeStatus(menu.Status, packageId, issues),
                        Lines: lines));
                }

                importBuyers[id] = new HostContracts.ImportBuyer(
                    id,
                    string.IsNullOrWhiteSpace(buyer.BuyerName) ? id : buyer.BuyerName.Trim(),
                    buyer.Remark,
                    HostEnums.ScopeStatus.Active,
                    HostEnums.PackageSelectionPolicyMode.ConflictError,
                    packages);
            }

            var request = new HostContracts.ConfigurationImportRequest
            {
                ParamDefinitions = paramDefinitions.Values
                    .OrderBy(item => item.ParamName, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                TestItems = importItems,
                StandardFamilies = importFamilies.Values
                    .OrderBy(item => item.StandardFamilyId, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                Standards = importStandards,
                Buyers = importBuyers.Values
                    .OrderBy(item => item.BuyerId, StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
                RuleSetPublications = Array.Empty<HostContracts.ImportRuleSetPublication>()
            };

            return new LegacyMappingResult(request, issues);
        }

        private static LegacyParamSchemaDto? DeserializeSchema(
            string? json,
            string? target,
            List<LegacyMigrationIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(json))
                return null;

            try
            {
                return JsonSerializer.Deserialize<LegacyParamSchemaDto>(json, LegacyJsonOptions);
            }
            catch (Exception ex)
            {
                AddIssue(
                    issues,
                    "LEGACY_PARAM_SCHEMA_INVALID",
                    $"ParamStructure.Schema JSON 无法解析：{ex.Message}",
                    target);
                return null;
            }
        }

        private static List<LegacyParamRequireDto> DeserializeParamRequirements(
            string? json,
            string? target,
            List<LegacyMigrationIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(json))
                return new List<LegacyParamRequireDto>();

            try
            {
                return JsonSerializer.Deserialize<List<LegacyParamRequireDto>>(json, LegacyJsonOptions)
                       ?? new List<LegacyParamRequireDto>();
            }
            catch (Exception ex)
            {
                AddIssue(
                    issues,
                    "LEGACY_TEST_ITEM_PARAM_JSON_INVALID",
                    $"TestItem.ParamRequireDefinition JSON 无法解析：{ex.Message}",
                    target);
                return new List<LegacyParamRequireDto>();
            }
        }

        private static HostEnums.ParamValueType EnsureParamDefinition(
            Dictionary<string, HostContracts.ImportParamDefinition> paramDefinitions,
            Dictionary<string, HostEnums.ParamValueType> paramTypes,
            string? rawName,
            string? typeName,
            List<LegacyMigrationIssue> issues,
            string? description = null)
        {
            var name = rawName?.Trim();
            if (string.IsNullOrWhiteSpace(name))
                return HostEnums.ParamValueType.String;

            var type = MapParamType(typeName);
            if (paramDefinitions.TryGetValue(name, out var existing))
            {
                if (existing.ValueType != type)
                {
                    AddIssue(
                        issues,
                        "LEGACY_PARAM_TYPE_CONFLICT",
                        $"参数 '{name}' 在旧数据中出现类型冲突（保留 {existing.ValueType}，忽略 {type}）。",
                        name);
                }

                return existing.ValueType;
            }

            paramDefinitions[name] = new HostContracts.ImportParamDefinition(
                name,
                type,
                name,
                Description: string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
                Status: HostEnums.ParamDefinitionStatus.Active);
            paramTypes[name] = type;
            return type;
        }

        private static HostEnums.ParamValueType MapParamType(string? typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
                return HostEnums.ParamValueType.String;

            var normalized = typeName.Trim().ToLowerInvariant();
            if (normalized.Contains("bool"))
                return HostEnums.ParamValueType.Boolean;
            if (normalized.Contains("decimal") ||
                normalized.Contains("double") ||
                normalized.Contains("single") ||
                normalized.Contains("float") ||
                normalized.Contains("int") ||
                normalized.Contains("long") ||
                normalized.Contains("short") ||
                normalized.Contains("number"))
            {
                return HostEnums.ParamValueType.Number;
            }

            if (normalized.Contains("datetime") || normalized.Contains("date"))
                return HostEnums.ParamValueType.Date;
            if (normalized.Contains("list") ||
                normalized.Contains("array") ||
                normalized.Contains("enumerable") ||
                normalized.Contains("collection"))
            {
                return HostEnums.ParamValueType.List;
            }

            if (normalized.Contains("dictionary") || normalized.Contains("object"))
                return HostEnums.ParamValueType.Object;
            return HostEnums.ParamValueType.String;
        }

        private static object? ConvertLegacyDefault(
            string? raw,
            HostEnums.ParamValueType type,
            string? paramName,
            List<LegacyMigrationIssue> issues)
        {
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            var trimmed = raw.Trim();
            switch (type)
            {
                case HostEnums.ParamValueType.Number:
                    if (decimal.TryParse(trimmed, NumberStyles.Any, CultureInfo.InvariantCulture, out var number))
                        return number;
                    AddIssue(
                        issues,
                        "LEGACY_PARAM_DEFAULT_INVALID",
                        $"参数 '{paramName}' 的默认值 '{raw}' 无法转换为数字，将保留字符串。",
                        paramName);
                    return raw;
                case HostEnums.ParamValueType.Boolean:
                    if (bool.TryParse(trimmed, out var boolean))
                        return boolean;
                    AddIssue(
                        issues,
                        "LEGACY_PARAM_DEFAULT_INVALID",
                        $"参数 '{paramName}' 的默认值 '{raw}' 无法转换为布尔值，将保留字符串。",
                        paramName);
                    return raw;
                case HostEnums.ParamValueType.Date:
                    if (DateTime.TryParse(trimmed, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date))
                        return date;
                    AddIssue(
                        issues,
                        "LEGACY_PARAM_DEFAULT_INVALID",
                        $"参数 '{paramName}' 的默认值 '{raw}' 无法转换为日期，将保留字符串。",
                        paramName);
                    return raw;
                default:
                    return raw;
            }
        }

        private static HostEnums.TestGroup MapTestGroup(
            byte value,
            string target,
            List<LegacyMigrationIssue> issues)
        {
            var legacyName = ((TestGroup)value).ToString();
            if (Enum.TryParse<HostEnums.TestGroup>(legacyName, true, out var group) &&
                Enum.IsDefined(group))
            {
                return group;
            }

            AddIssue(issues, "LEGACY_TEST_GROUP_UNKNOWN", $"未知 TestGroup 值 {value}，回退 Physics。", target);
            return HostEnums.TestGroup.Physics;
        }

        private static HostEnums.TestItemStatus MapTestItemStatus(
            byte value,
            string target,
            List<LegacyMigrationIssue> issues)
        {
            var legacyName = ((Status)value).ToString();
            if (Enum.TryParse<HostEnums.TestItemStatus>(legacyName, true, out var status) &&
                Enum.IsDefined(status))
            {
                return status;
            }

            AddIssue(issues, "LEGACY_STATUS_UNKNOWN", $"未知 TestItem Status 值 {value}，回退 Draft。", target);
            return HostEnums.TestItemStatus.Draft;
        }

        private static HostEnums.ScopeStatus MapScopeStatus(
            byte value,
            string target,
            List<LegacyMigrationIssue> issues)
        {
            var legacyName = ((Status)value).ToString();
            if (Enum.TryParse<HostEnums.ScopeStatus>(legacyName, true, out var status) &&
                Enum.IsDefined(status))
            {
                return status;
            }

            AddIssue(issues, "LEGACY_STATUS_UNKNOWN", $"未知 Status 值 {value}，回退 Draft。", target);
            return HostEnums.ScopeStatus.Draft;
        }

        private static void AddIssue(
            List<LegacyMigrationIssue> issues,
            string code,
            string message,
            string? target)
            => issues.Add(new LegacyMigrationIssue(code, message, target));

        internal sealed record LegacyMappingResult(
            HostContracts.ConfigurationImportRequest Request,
            IReadOnlyList<LegacyMigrationIssue> Issues);

        private sealed class LegacyParamRequireDto
        {
            public string ParamName { get; set; } = string.Empty;
            public string ParamTypeName { get; set; } = "System.String";
            public bool IsRequired { get; set; } = true;
            public string? UniversalDefault { get; set; }
            public Dictionary<string, string> StandardDefaults { get; set; } = new();
        }

        private sealed class LegacyParamSchemaDto
        {
            public LegacyParamDefinitionDto? RequiredParam { get; set; }
            public List<LegacyConditionRequirementDto>? ConditionRequirements { get; set; }
        }

        private sealed class LegacyParamDefinitionDto
        {
            public string Name { get; set; } = string.Empty;
            public string ValueTypeName { get; set; } = "System.String";
            public string Description { get; set; } = string.Empty;
            public bool IsNullable { get; set; }
            public string? DefaultValue { get; set; }
        }

        private sealed class LegacyConditionRequirementDto
        {
            public string FieldName { get; set; } = string.Empty;
        }
    }
}

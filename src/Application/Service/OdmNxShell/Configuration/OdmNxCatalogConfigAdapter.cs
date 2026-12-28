using NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration;
using NX_lims_Softlines_Command_System.src.Application.Interface;
using HostContracts = OdmNx.Host.Application.Contracts;
using HostEnums = OdmNx.Host.Domain.Enums;
using HostInterfaces = OdmNx.Host.Application.Interfaces;
using OldShare = NX_lims_Softlines_Command_System.src.Domain.Share;

namespace NX_lims_Softlines_Command_System.src.Application.Service.OdmNxShell.Configuration
{
    /// <summary>
    /// 旧 Web Shell 的 Host 配置目录 Adapter：
    /// 旧侧 DTO ↔ Host.Application Command/DTO，调用 Host Application 服务，不直接触碰 Host Domain/Infrastructure。
    /// </summary>
    internal sealed class OdmNxCatalogConfigAdapter : IOdmNxCatalogConfigPort
    {
        private readonly HostInterfaces.IParamDefinitionService _paramDefinitions;
        private readonly HostInterfaces.ITestItemService _testItems;
        private readonly HostInterfaces.IStandardFamilyService _standardFamilies;
        private readonly HostInterfaces.IStandardService _standards;
        private readonly HostInterfaces.IBuyerService _buyers;
        private readonly HostInterfaces.IProcedureProfileService _procedureProfiles;

        public OdmNxCatalogConfigAdapter(
            HostInterfaces.IParamDefinitionService paramDefinitions,
            HostInterfaces.ITestItemService testItems,
            HostInterfaces.IStandardFamilyService standardFamilies,
            HostInterfaces.IStandardService standards,
            HostInterfaces.IBuyerService buyers,
            HostInterfaces.IProcedureProfileService procedureProfiles)
        {
            _paramDefinitions = paramDefinitions ?? throw new ArgumentNullException(nameof(paramDefinitions));
            _testItems = testItems ?? throw new ArgumentNullException(nameof(testItems));
            _standardFamilies = standardFamilies ?? throw new ArgumentNullException(nameof(standardFamilies));
            _standards = standards ?? throw new ArgumentNullException(nameof(standards));
            _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
            _procedureProfiles = procedureProfiles ?? throw new ArgumentNullException(nameof(procedureProfiles));
        }

        // ===== ParamDefinition =====

        public async Task<OldShare.Result<OdmNxParamDefinitionView>> CreateParamDefinitionAsync(
            OdmNxCreateParamDefinitionRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxParamDefinitionView>("CreateParamDefinition request is required.");
            if (!TryParseEnum<HostEnums.ParamValueType>(request.ValueType, out var valueType))
                return InvalidEnum<OdmNxParamDefinitionView>("param valueType", request.ValueType);

            var result = await _paramDefinitions.CreateAsync(
                new HostContracts.CreateParamDefinitionCommand(
                    request.ParamName,
                    valueType,
                    request.DisplayName,
                    request.Description,
                    request.Unit,
                    request.Precision,
                    request.AllowedValues),
                ct);
            return MapResult(result, MapParam);
        }

        public async Task<OldShare.Result<OdmNxParamDefinitionView>> UpdateParamDefinitionAsync(
            string paramName,
            OdmNxUpdateParamDefinitionRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxParamDefinitionView>("UpdateParamDefinition request is required.");
            if (!TryParseEnum<HostEnums.ParamValueType>(request.ValueType, out var valueType))
                return InvalidEnum<OdmNxParamDefinitionView>("param valueType", request.ValueType);

            var result = await _paramDefinitions.UpdateAsync(
                paramName,
                new HostContracts.UpdateParamDefinitionCommand(
                    valueType,
                    request.DisplayName,
                    request.Description,
                    request.Unit,
                    request.Precision,
                    request.AllowedValues),
                ct);
            return MapResult(result, MapParam);
        }

        public async Task<OldShare.Result<OdmNxParamDefinitionView>> ActivateParamDefinitionAsync(
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _paramDefinitions.ActivateAsync(paramName, ct), MapParam);

        public async Task<OldShare.Result<OdmNxParamDefinitionView>> DeprecateParamDefinitionAsync(
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _paramDefinitions.DeprecateAsync(paramName, ct), MapParam);

        public async Task<OldShare.Result<OdmNxParamDefinitionView>> GetParamDefinitionAsync(
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _paramDefinitions.GetAsync(paramName, ct), MapParam);

        // ===== TestItem =====

        public async Task<OldShare.Result<OdmNxTestItemView>> CreateTestItemAsync(
            OdmNxCreateTestItemRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxTestItemView>("CreateTestItem request is required.");
            if (!TryParseEnum<HostEnums.TestGroup>(request.Group, out var group))
                return InvalidEnum<OdmNxTestItemView>("test group", request.Group);
            if (!TryParseEnum<HostEnums.TestItemStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxTestItemView>("test item status", request.Status);

            var result = await _testItems.CreateAsync(
                new HostContracts.CreateTestItemCommand(
                    request.TestItemId,
                    request.NameEn,
                    request.NameChn,
                    request.Description,
                    group,
                    request.IsFeasible,
                    status),
                ct);
            return MapResult(result, MapTestItem);
        }

        public async Task<OldShare.Result<OdmNxTestItemView>> UpdateTestItemAsync(
            OdmNxUpdateTestItemRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxTestItemView>("UpdateTestItem request is required.");
            if (!TryParseEnum<HostEnums.TestGroup>(request.Group, out var group))
                return InvalidEnum<OdmNxTestItemView>("test group", request.Group);

            var result = await _testItems.UpdateAsync(
                new HostContracts.UpdateTestItemCommand(
                    request.TestItemId,
                    request.NameEn,
                    request.NameChn,
                    request.Description,
                    group,
                    request.IsFeasible),
                ct);
            return MapResult(result, MapTestItem);
        }

        public async Task<OldShare.Result<OdmNxTestItemView>> ChangeTestItemStatusAsync(
            string testItemId,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.TestItemStatus>(status, out var parsed))
                return InvalidEnum<OdmNxTestItemView>("test item status", status);

            return MapResult(await _testItems.ChangeStatusAsync(testItemId, parsed, ct), MapTestItem);
        }

        public async Task<OldShare.Result<OdmNxTestItemView>> AddRequirementGroupAsync(
            OdmNxAddRequirementGroupRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxTestItemView>("AddRequirementGroup request is required.");
            if (!TryParseEnum<HostEnums.RequirementGroupRole>(request.Role, out var role))
                return InvalidEnum<OdmNxTestItemView>("requirement group role", request.Role);

            var result = await _testItems.AddRequirementGroupAsync(
                new HostContracts.AddRequirementGroupCommand(
                    request.TestItemId,
                    request.GroupKey,
                    request.DisplayName,
                    role,
                    request.ActivationConditionJson,
                    request.RequiredCapabilities),
                ct);
            return MapResult(result, MapTestItem);
        }

        public async Task<OldShare.Result<OdmNxTestItemView>> UpdateRequirementGroupAsync(
            OdmNxUpdateRequirementGroupRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxTestItemView>("UpdateRequirementGroup request is required.");
            if (!TryParseEnum<HostEnums.RequirementGroupRole>(request.Role, out var role))
                return InvalidEnum<OdmNxTestItemView>("requirement group role", request.Role);

            var result = await _testItems.UpdateRequirementGroupAsync(
                new HostContracts.UpdateRequirementGroupCommand(
                    request.TestItemId,
                    request.GroupKey,
                    request.DisplayName,
                    role,
                    request.ActivationConditionJson,
                    request.RequiredCapabilities),
                ct);
            return MapResult(result, MapTestItem);
        }

        public async Task<OldShare.Result<OdmNxTestItemView>> SetTestItemRequirementAsync(
            OdmNxSetTestItemRequirementRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxTestItemView>("SetTestItemRequirement request is required.");
            if (!TryParseEnum<HostEnums.RequirementMissingPolicy>(request.MissingPolicy, out var missingPolicy))
                return InvalidEnum<OdmNxTestItemView>("missing policy", request.MissingPolicy);
            if (!TryParseSourcePrecedence(request.SourcePrecedence, out var precedence))
                return OldShare.Result<OdmNxTestItemView>.Fail(
                    "Unsupported sourcePrecedence value.",
                    HostContracts.HostErrorCodes.InvalidRequest);

            var result = await _testItems.SetRequirementAsync(
                new HostContracts.SetTestItemRequirementCommand(
                    request.TestItemId,
                    request.GroupKey,
                    request.ParamName,
                    request.IsRequired,
                    missingPolicy,
                    request.DefaultValue,
                    request.SourcePreference,
                    request.IsSealed,
                    precedence,
                    request.IsEligibleAsCondition),
                ct);
            return MapResult(result, MapTestItem);
        }

        public async Task<OldShare.Result<OdmNxTestItemView>> GetTestItemAsync(
            string testItemId,
            CancellationToken ct = default)
            => MapResult(await _testItems.GetAsync(testItemId, ct), MapTestItem);

        // ===== StandardFamily =====

        public async Task<OldShare.Result<OdmNxStandardFamilyView>> CreateStandardFamilyAsync(
            OdmNxCreateStandardFamilyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxStandardFamilyView>("CreateStandardFamily request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxStandardFamilyView>("scope status", request.Status);

            var result = await _standardFamilies.CreateAsync(
                new HostContracts.CreateStandardFamilyCommand(
                    request.StandardFamilyId,
                    request.Name,
                    request.Description,
                    request.RuleSetRef,
                    status,
                    request.ProvidedCapabilities,
                    request.SourcePriority),
                ct);
            return MapResult(result, MapStandardFamily);
        }

        public async Task<OldShare.Result<OdmNxStandardFamilyView>> UpdateStandardFamilyAsync(
            OdmNxUpdateStandardFamilyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxStandardFamilyView>("UpdateStandardFamily request is required.");

            var result = await _standardFamilies.UpdateAsync(
                new HostContracts.UpdateStandardFamilyCommand(
                    request.StandardFamilyId,
                    request.Name,
                    request.Description,
                    request.RuleSetRef,
                    request.ProvidedCapabilities,
                    request.SourcePriority),
                ct);
            return MapResult(result, MapStandardFamily);
        }

        public async Task<OldShare.Result<OdmNxStandardFamilyView>> ChangeStandardFamilyStatusAsync(
            string familyId,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxStandardFamilyView>("scope status", status);

            return MapResult(await _standardFamilies.ChangeStatusAsync(familyId, parsed, ct), MapStandardFamily);
        }

        public async Task<OldShare.Result<OdmNxStandardFamilyView>> SetStandardFamilyContributionAsync(
            OdmNxSetStandardFamilyContributionRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxStandardFamilyView>("SetStandardFamilyContribution request is required.");

            var result = await _standardFamilies.SetContributionAsync(
                new HostContracts.SetStandardFamilyContributionCommand(
                    request.StandardFamilyId,
                    request.ParamName,
                    request.IsDefaultProducer,
                    request.Priority,
                    request.RequiredInputs,
                    request.IsSealed,
                    request.IsEligibleAsCondition),
                ct);
            return MapResult(result, MapStandardFamily);
        }

        public async Task<OldShare.Result<OdmNxStandardFamilyView>> GetStandardFamilyAsync(
            string familyId,
            CancellationToken ct = default)
            => MapResult(await _standardFamilies.GetAsync(familyId, ct), MapStandardFamily);

        // ===== Standard =====

        public async Task<OldShare.Result<OdmNxStandardView>> CreateStandardAsync(
            OdmNxCreateStandardRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxStandardView>("CreateStandard request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxStandardView>("scope status", request.Status);

            var result = await _standards.CreateAsync(
                new HostContracts.CreateStandardCommand(
                    request.StandardId,
                    request.Name,
                    request.StandardCode,
                    request.FamilyId,
                    request.Description,
                    request.RuleSetRef,
                    status,
                    request.ProvidedCapabilities,
                    request.SourcePriority),
                ct);
            return MapResult(result, MapStandard);
        }

        public async Task<OldShare.Result<OdmNxStandardView>> UpdateStandardAsync(
            OdmNxUpdateStandardRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxStandardView>("UpdateStandard request is required.");

            var result = await _standards.UpdateAsync(
                new HostContracts.UpdateStandardCommand(
                    request.StandardId,
                    request.Name,
                    request.StandardCode,
                    request.FamilyId,
                    request.Description,
                    request.RuleSetRef,
                    request.ProvidedCapabilities,
                    request.SourcePriority),
                ct);
            return MapResult(result, MapStandard);
        }

        public async Task<OldShare.Result<OdmNxStandardView>> ChangeStandardStatusAsync(
            string standardId,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxStandardView>("scope status", status);

            return MapResult(await _standards.ChangeStatusAsync(standardId, parsed, ct), MapStandard);
        }

        public async Task<OldShare.Result<OdmNxStandardView>> SetStandardContributionAsync(
            OdmNxSetStandardContributionRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxStandardView>("SetStandardContribution request is required.");

            var result = await _standards.SetContributionAsync(
                new HostContracts.SetStandardContributionCommand(
                    request.StandardId,
                    request.ParamName,
                    request.IsDefaultProducer,
                    request.Priority,
                    request.RequiredInputs,
                    request.IsSealed,
                    request.IsEligibleAsCondition),
                ct);
            return MapResult(result, MapStandard);
        }

        public async Task<OldShare.Result<OdmNxStandardView>> GetStandardAsync(
            string standardId,
            CancellationToken ct = default)
            => MapResult(await _standards.GetAsync(standardId, ct), MapStandard);

        // ===== Buyer =====

        public async Task<OldShare.Result<OdmNxBuyerView>> CreateBuyerAsync(
            OdmNxCreateBuyerRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("CreateBuyer request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxBuyerView>("buyer status", request.Status);
            if (!TryParseEnum<HostEnums.PackageSelectionPolicyMode>(
                    request.DefaultPackageSelectionPolicy,
                    out var policy))
            {
                return InvalidEnum<OdmNxBuyerView>("package selection policy", request.DefaultPackageSelectionPolicy);
            }

            var result = await _buyers.CreateAsync(
                new HostContracts.CreateBuyerCommand(
                    request.BuyerId,
                    request.Name,
                    request.Description,
                    status,
                    policy),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> UpdateBuyerAsync(
            OdmNxUpdateBuyerRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("UpdateBuyer request is required.");
            if (!TryParseEnum<HostEnums.PackageSelectionPolicyMode>(
                    request.DefaultPackageSelectionPolicy,
                    out var policy))
            {
                return InvalidEnum<OdmNxBuyerView>("package selection policy", request.DefaultPackageSelectionPolicy);
            }

            var result = await _buyers.UpdateAsync(
                new HostContracts.UpdateBuyerCommand(
                    request.BuyerId,
                    request.Name,
                    request.Description,
                    policy),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> ChangeBuyerStatusAsync(
            string buyerId,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxBuyerView>("buyer status", status);

            return MapResult(await _buyers.ChangeStatusAsync(buyerId, parsed, ct), MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> AddBuyerPackageAsync(
            OdmNxAddBuyerPackageRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("AddBuyerPackage request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxBuyerView>("package status", request.Status);

            var result = await _buyers.AddPackageAsync(
                new HostContracts.AddBuyerPackageCommand(
                    request.BuyerId,
                    request.PackageId,
                    request.MenuName,
                    request.PackageCode,
                    request.Version,
                    status),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> UpdateBuyerPackageAsync(
            OdmNxUpdateBuyerPackageRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("UpdateBuyerPackage request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxBuyerView>("package status", request.Status);

            var result = await _buyers.UpdatePackageAsync(
                new HostContracts.UpdateBuyerPackageCommand(
                    request.BuyerId,
                    request.PackageId,
                    request.MenuName,
                    request.PackageCode,
                    request.Version,
                    status),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> AddPackageLineAsync(
            OdmNxAddPackageLineRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("AddPackageLine request is required.");

            var result = await _buyers.AddPackageLineAsync(
                new HostContracts.AddPackageLineCommand(
                    request.BuyerId,
                    request.PackageId,
                    request.LineId,
                    request.TestItemId,
                    request.StandardFamilyId,
                    request.StandardId,
                    request.RuleSetRef,
                    request.Priority,
                    request.IsDefault,
                    request.Description),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> UpdatePackageLineAsync(
            OdmNxUpdatePackageLineRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("UpdatePackageLine request is required.");

            var result = await _buyers.UpdatePackageLineAsync(
                new HostContracts.UpdatePackageLineCommand(
                    request.BuyerId,
                    request.PackageId,
                    request.LineId,
                    request.TestItemId,
                    request.StandardFamilyId,
                    request.StandardId,
                    request.RuleSetRef,
                    request.Priority,
                    request.IsDefault,
                    request.Description),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> AddBuyerManualPolicyAsync(
            OdmNxAddBuyerManualPolicyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("AddBuyerManualPolicy request is required.");
            if (!TryParseEnum<HostEnums.BuyerManualPolicyType>(request.PolicyType, out var policyType))
                return InvalidEnum<OdmNxBuyerView>("manual policy type", request.PolicyType);

            var result = await _buyers.AddManualPolicyAsync(
                new HostContracts.AddBuyerManualPolicyCommand(
                    request.BuyerId,
                    request.PolicyKey,
                    policyType,
                    request.RuleSetRef,
                    request.TargetScope,
                    request.TargetParameters,
                    request.IsEnabled),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> UpdateBuyerManualPolicyAsync(
            OdmNxUpdateBuyerManualPolicyRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxBuyerView>("UpdateBuyerManualPolicy request is required.");
            if (!TryParseEnum<HostEnums.BuyerManualPolicyType>(request.PolicyType, out var policyType))
                return InvalidEnum<OdmNxBuyerView>("manual policy type", request.PolicyType);

            var result = await _buyers.UpdateManualPolicyAsync(
                new HostContracts.UpdateBuyerManualPolicyCommand(
                    request.BuyerId,
                    request.PolicyKey,
                    policyType,
                    request.RuleSetRef,
                    request.TargetScope,
                    request.TargetParameters,
                    request.IsEnabled),
                ct);
            return MapResult(result, MapBuyer);
        }

        public async Task<OldShare.Result<OdmNxBuyerView>> GetBuyerAsync(
            string buyerId,
            CancellationToken ct = default)
            => MapResult(await _buyers.GetAsync(buyerId, ct), MapBuyer);

        // ===== ProcedureProfile =====

        public async Task<OldShare.Result<IReadOnlyList<OdmNxProcedureProfileView>>> ListProcedureProfilesAsync(
            CancellationToken ct = default)
            => MapListResult(await _procedureProfiles.ListAsync(ct), MapProcedureProfile);

        public async Task<OldShare.Result<OdmNxProcedureProfileView>> GetProcedureProfileAsync(
            string profileId,
            CancellationToken ct = default)
            => MapResult(await _procedureProfiles.GetAsync(profileId, ct), MapProcedureProfile);

        public async Task<OldShare.Result<OdmNxProcedureProfileView>> CreateProcedureProfileAsync(
            OdmNxCreateProcedureProfileRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxProcedureProfileView>("CreateProcedureProfile request is required.");
            if (!TryParseEnum<HostEnums.ScopeStatus>(request.Status, out var status))
                return InvalidEnum<OdmNxProcedureProfileView>("scope status", request.Status);

            var result = await _procedureProfiles.CreateAsync(
                new HostContracts.CreateProcedureProfileCommand(
                    request.ProcedureProfileId,
                    request.Name,
                    request.Description,
                    request.RuleSetRef,
                    status,
                    request.ProvidedCapabilities,
                    request.SourcePriority),
                ct);
            return MapResult(result, MapProcedureProfile);
        }

        public async Task<OldShare.Result<OdmNxProcedureProfileView>> UpdateProcedureProfileAsync(
            OdmNxUpdateProcedureProfileRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxProcedureProfileView>("UpdateProcedureProfile request is required.");

            var result = await _procedureProfiles.UpdateAsync(
                new HostContracts.UpdateProcedureProfileCommand(
                    request.ProcedureProfileId,
                    request.Name,
                    request.Description,
                    request.RuleSetRef,
                    request.ProvidedCapabilities,
                    request.SourcePriority),
                ct);
            return MapResult(result, MapProcedureProfile);
        }

        public async Task<OldShare.Result<OdmNxProcedureProfileView>> ChangeProcedureProfileStatusAsync(
            string profileId,
            string status,
            CancellationToken ct = default)
        {
            if (!TryParseEnum<HostEnums.ScopeStatus>(status, out var parsed))
                return InvalidEnum<OdmNxProcedureProfileView>("scope status", status);

            return MapResult(await _procedureProfiles.ChangeStatusAsync(profileId, parsed, ct), MapProcedureProfile);
        }

        public async Task<OldShare.Result<OdmNxProcedureProfileView>> SetProcedureProfileContributionAsync(
            OdmNxSetProcedureProfileContributionRequest request,
            CancellationToken ct = default)
        {
            if (request is null)
                return InvalidRequest<OdmNxProcedureProfileView>("SetProcedureProfileContribution request is required.");

            var result = await _procedureProfiles.SetContributionAsync(
                new HostContracts.SetProcedureProfileContributionCommand(
                    request.ProcedureProfileId,
                    request.ParamName,
                    request.IsDefaultProducer,
                    request.Priority,
                    request.RequiredInputs,
                    request.IsSealed,
                    request.IsEligibleAsCondition),
                ct);
            return MapResult(result, MapProcedureProfile);
        }

        private static OdmNxProcedureProfileView MapProcedureProfile(HostContracts.ProcedureProfileDto dto)
            => new(
                dto.ProcedureProfileId,
                dto.Name,
                dto.Description,
                dto.RuleSetRef,
                dto.Status.ToString(),
                dto.ProvidedCapabilities,
                dto.ProvidedParameters.Select(MapContribution).ToArray(),
                dto.SourcePriority,
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        // ===== Lists =====

        public async Task<OldShare.Result<IReadOnlyList<OdmNxParamDefinitionView>>> ListParamDefinitionsAsync(
            CancellationToken ct = default)
            => MapListResult(await _paramDefinitions.ListAsync(ct), MapParam);

        public async Task<OldShare.Result<IReadOnlyList<OdmNxTestItemView>>> ListTestItemsAsync(
            CancellationToken ct = default)
            => MapListResult(await _testItems.ListAsync(ct), MapTestItem);

        public async Task<OldShare.Result<IReadOnlyList<OdmNxStandardFamilyView>>> ListStandardFamiliesAsync(
            CancellationToken ct = default)
            => MapListResult(await _standardFamilies.ListAsync(ct), MapStandardFamily);

        public async Task<OldShare.Result<IReadOnlyList<OdmNxStandardView>>> ListStandardsAsync(
            CancellationToken ct = default)
            => MapListResult(await _standards.ListAsync(ct), MapStandard);

        public async Task<OldShare.Result<IReadOnlyList<OdmNxBuyerView>>> ListBuyersAsync(
            CancellationToken ct = default)
            => MapListResult(await _buyers.ListAsync(ct), MapBuyer);

        // ===== Paged Search / Candidates =====

        public Task<OldShare.Result<OdmNxPagedResult<OdmNxParamDefinitionView>>> SearchParamDefinitionsAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default)
            => SearchCatalogAsync(
                () => _paramDefinitions.ListAsync(ct),
                MapParam,
                item => item.Status.ToString(),
                item => $"{item.ParamName} {item.DisplayName} {item.Description} {item.Unit}",
                query);

        public Task<OldShare.Result<OdmNxPagedResult<OdmNxTestItemView>>> SearchTestItemsAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default)
            => SearchCatalogAsync(
                () => _testItems.ListAsync(ct),
                MapTestItem,
                item => item.Status.ToString(),
                item => $"{item.TestItemId} {item.NameEn} {item.NameChn} {item.Description} {item.Group}",
                query);

        public Task<OldShare.Result<OdmNxPagedResult<OdmNxStandardFamilyView>>> SearchStandardFamiliesAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default)
            => SearchCatalogAsync(
                () => _standardFamilies.ListAsync(ct),
                MapStandardFamily,
                item => item.Status.ToString(),
                item => $"{item.StandardFamilyId} {item.Code} {item.Name} {item.Description}",
                query);

        public Task<OldShare.Result<OdmNxPagedResult<OdmNxStandardView>>> SearchStandardsAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default)
            => SearchCatalogAsync(
                () => _standards.ListAsync(ct),
                MapStandard,
                item => item.Status.ToString(),
                item => $"{item.StandardId} {item.StandardCode} {item.Name} {item.Description} {item.FamilyId}",
                query);

        public Task<OldShare.Result<OdmNxPagedResult<OdmNxBuyerView>>> SearchBuyersAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default)
            => SearchCatalogAsync(
                () => _buyers.ListAsync(ct),
                MapBuyer,
                item => item.Status.ToString(),
                item => $"{item.BuyerId} {item.Code} {item.Name} {item.Description}",
                query);

        public Task<OldShare.Result<OdmNxPagedResult<OdmNxProcedureProfileView>>> SearchProcedureProfilesAsync(
            OdmNxCatalogSearchQuery query,
            CancellationToken ct = default)
            => SearchCatalogAsync(
                () => _procedureProfiles.ListAsync(ct),
                MapProcedureProfile,
                item => item.Status.ToString(),
                item => $"{item.ProcedureProfileId} {item.Name} {item.Description}",
                query);

        public Task<OldShare.Result<IReadOnlyList<OdmNxParamDefinitionView>>> ListActiveParamDefinitionsAsync(
            string? keyword = null,
            CancellationToken ct = default)
            => CandidateListAsync(
                () => _paramDefinitions.ListAsync(ct),
                MapParam,
                item => item.Status.ToString(),
                item => $"{item.ParamName} {item.DisplayName} {item.Description} {item.Unit}",
                keyword);

        public Task<OldShare.Result<IReadOnlyList<OdmNxTestItemView>>> ListActiveTestItemsAsync(
            string? keyword = null,
            CancellationToken ct = default)
            => CandidateListAsync(
                () => _testItems.ListAsync(ct),
                MapTestItem,
                item => item.Status.ToString(),
                item => $"{item.TestItemId} {item.NameEn} {item.NameChn} {item.Description} {item.Group}",
                keyword);

        public Task<OldShare.Result<IReadOnlyList<OdmNxStandardFamilyView>>> ListActiveStandardFamiliesAsync(
            string? keyword = null,
            CancellationToken ct = default)
            => CandidateListAsync(
                () => _standardFamilies.ListAsync(ct),
                MapStandardFamily,
                item => item.Status.ToString(),
                item => $"{item.StandardFamilyId} {item.Code} {item.Name} {item.Description}",
                keyword);

        public Task<OldShare.Result<IReadOnlyList<OdmNxStandardView>>> ListActiveStandardsAsync(
            string? keyword = null,
            CancellationToken ct = default)
            => CandidateListAsync(
                () => _standards.ListAsync(ct),
                MapStandard,
                item => item.Status.ToString(),
                item => $"{item.StandardId} {item.StandardCode} {item.Name} {item.Description} {item.FamilyId}",
                keyword);

        public Task<OldShare.Result<IReadOnlyList<OdmNxBuyerView>>> ListActiveBuyersAsync(
            string? keyword = null,
            CancellationToken ct = default)
            => CandidateListAsync(
                () => _buyers.ListAsync(ct),
                MapBuyer,
                item => item.Status.ToString(),
                item => $"{item.BuyerId} {item.Code} {item.Name} {item.Description}",
                keyword);

        public Task<OldShare.Result<IReadOnlyList<OdmNxProcedureProfileView>>> ListActiveProcedureProfilesAsync(
            string? keyword = null,
            CancellationToken ct = default)
            => CandidateListAsync(
                () => _procedureProfiles.ListAsync(ct),
                MapProcedureProfile,
                item => item.Status.ToString(),
                item => $"{item.ProcedureProfileId} {item.Name} {item.Description}",
                keyword);

        private static async Task<OldShare.Result<OdmNxPagedResult<TView>>> SearchCatalogAsync<THost, TView>(
            Func<Task<HostContracts.Result<IReadOnlyList<THost>>>> listAsync,
            Func<THost, TView> mapper,
            Func<THost, string?> statusSelector,
            Func<THost, string> searchTextSelector,
            OdmNxCatalogSearchQuery? query)
        {
            if (query is null)
                return InvalidRequest<OdmNxPagedResult<TView>>("Search query is required.");
            if (query.Page < 1 || query.PageSize < 1 || query.PageSize > 200)
                return InvalidRequest<OdmNxPagedResult<TView>>("Page must be >= 1 and pageSize must be between 1 and 200.");

            var listed = await listAsync();
            if (listed.IsFailure)
            {
                var error = listed.Error!;
                return OldShare.Result<OdmNxPagedResult<TView>>.Fail(error.Message, error.Code, error.Details);
            }

            IEnumerable<THost> items = listed.Value!;
            if (!string.IsNullOrWhiteSpace(query.Status))
            {
                var status = query.Status.Trim();
                items = items.Where(item =>
                    string.Equals(statusSelector(item)?.Trim(), status, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(query.Keyword))
            {
                var keyword = query.Keyword.Trim();
                items = items.Where(item =>
                    searchTextSelector(item).Contains(keyword, StringComparison.OrdinalIgnoreCase));
            }

            var filtered = items.ToArray();
            var totalPages = filtered.Length == 0
                ? 0
                : (int)Math.Ceiling(filtered.Length / (double)query.PageSize);
            var pageItems = filtered
                .Skip((query.Page - 1) * query.PageSize)
                .Take(query.PageSize)
                .Select(mapper)
                .ToArray();

            return OldShare.Result<OdmNxPagedResult<TView>>.Ok(new OdmNxPagedResult<TView>(
                pageItems,
                query.Page,
                query.PageSize,
                filtered.Length,
                totalPages));
        }

        private static async Task<OldShare.Result<IReadOnlyList<TView>>> CandidateListAsync<THost, TView>(
            Func<Task<HostContracts.Result<IReadOnlyList<THost>>>> listAsync,
            Func<THost, TView> mapper,
            Func<THost, string?> statusSelector,
            Func<THost, string> searchTextSelector,
            string? keyword)
        {
            var listed = await listAsync();
            if (listed.IsFailure)
            {
                var error = listed.Error!;
                return OldShare.Result<IReadOnlyList<TView>>.Fail(error.Message, error.Code, error.Details);
            }

            IEnumerable<THost> items = listed.Value!.Where(item =>
                string.Equals(statusSelector(item)?.Trim(), "Active", StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(keyword))
            {
                var trimmed = keyword.Trim();
                items = items.Where(item =>
                    searchTextSelector(item).Contains(trimmed, StringComparison.OrdinalIgnoreCase));
            }

            return OldShare.Result<IReadOnlyList<TView>>.Ok(items.Select(mapper).ToArray());
        }

        private static OldShare.Result<IReadOnlyList<TView>> MapListResult<THost, TView>(
            HostContracts.Result<IReadOnlyList<THost>> hostResult,
            Func<THost, TView> mapper)
        {
            if (hostResult.IsFailure)
            {
                var error = hostResult.Error!;
                return OldShare.Result<IReadOnlyList<TView>>.Fail(error.Message, error.Code, error.Details);
            }

            return OldShare.Result<IReadOnlyList<TView>>.Ok(
                hostResult.Value!.Select(mapper).ToArray());
        }

        // ===== Removals =====

        public async Task<OldShare.Result<OdmNxProcedureProfileView>> RemoveProcedureProfileContributionAsync(
            string profileId,
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _procedureProfiles.RemoveContributionAsync(profileId, paramName, ct), MapProcedureProfile);

        public async Task<OldShare.Result<OdmNxTestItemView>> RemoveRequirementGroupAsync(
            string testItemId,
            string groupKey,
            CancellationToken ct = default)
            => MapResult(await _testItems.RemoveRequirementGroupAsync(testItemId, groupKey, ct), MapTestItem);

        public async Task<OldShare.Result<OdmNxTestItemView>> RemoveTestItemRequirementAsync(
            string testItemId,
            string groupKey,
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _testItems.RemoveRequirementAsync(testItemId, groupKey, paramName, ct), MapTestItem);

        public async Task<OldShare.Result<OdmNxStandardFamilyView>> RemoveStandardFamilyContributionAsync(
            string familyId,
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _standardFamilies.RemoveContributionAsync(familyId, paramName, ct), MapStandardFamily);

        public async Task<OldShare.Result<OdmNxStandardView>> RemoveStandardContributionAsync(
            string standardId,
            string paramName,
            CancellationToken ct = default)
            => MapResult(await _standards.RemoveContributionAsync(standardId, paramName, ct), MapStandard);

        public async Task<OldShare.Result<OdmNxBuyerView>> RemoveBuyerPackageAsync(
            string buyerId,
            string packageId,
            CancellationToken ct = default)
            => MapResult(await _buyers.RemovePackageAsync(buyerId, packageId, ct), MapBuyer);

        public async Task<OldShare.Result<OdmNxBuyerView>> RemovePackageLineAsync(
            string buyerId,
            string packageId,
            string lineId,
            CancellationToken ct = default)
            => MapResult(await _buyers.RemovePackageLineAsync(buyerId, packageId, lineId, ct), MapBuyer);

        public async Task<OldShare.Result<OdmNxBuyerView>> RemoveBuyerManualPolicyAsync(
            string buyerId,
            string policyKey,
            CancellationToken ct = default)
            => MapResult(await _buyers.RemoveManualPolicyAsync(buyerId, policyKey, ct), MapBuyer);

        // ===== Mapping =====

        private static OldShare.Result<TView> MapResult<THost, TView>(
            HostContracts.Result<THost> hostResult,
            Func<THost, TView> mapper)
        {
            if (hostResult.IsFailure)
            {
                var error = hostResult.Error!;
                return OldShare.Result<TView>.Fail(error.Message, error.Code, error.Details);
            }

            return OldShare.Result<TView>.Ok(mapper(hostResult.Value!));
        }

        private static OldShare.Result<T> InvalidRequest<T>(string message)
            => OldShare.Result<T>.Fail(message, HostContracts.HostErrorCodes.InvalidRequest);

        private static OldShare.Result<T> InvalidEnum<T>(string field, string? value)
            => OldShare.Result<T>.Fail(
                $"Unsupported {field} '{value}'.",
                HostContracts.HostErrorCodes.InvalidRequest);

        private static bool TryParseEnum<TEnum>(string? raw, out TEnum value)
            where TEnum : struct, Enum
        {
            value = default;
            if (string.IsNullOrWhiteSpace(raw))
                return false;
            return Enum.TryParse(raw.Trim(), true, out value) && Enum.IsDefined(value);
        }

        private static bool TryParseSourcePrecedence(
            IReadOnlyList<string>? raw,
            out IReadOnlyList<HostEnums.ParameterSourceKind>? parsed)
        {
            parsed = null;
            if (raw is null || raw.Count == 0)
                return true;

            var list = new List<HostEnums.ParameterSourceKind>();
            foreach (var item in raw)
            {
                if (!TryParseEnum<HostEnums.ParameterSourceKind>(item, out var value))
                    return false;
                list.Add(value);
            }

            parsed = list;
            return true;
        }

        private static OdmNxParamDefinitionView MapParam(HostContracts.ParamDefinitionDto dto)
            => new(
                dto.ParamName,
                dto.ValueType.ToString(),
                dto.Unit,
                dto.Precision,
                dto.DisplayName,
                dto.Description,
                dto.AllowedValues,
                dto.Status.ToString(),
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxTestItemView MapTestItem(HostContracts.TestItemDto dto)
            => new(
                dto.TestItemId,
                dto.NameEn,
                dto.NameChn,
                dto.Description,
                dto.Group.ToString(),
                dto.IsFeasible,
                dto.Status.ToString(),
                dto.RequirementGroups.Select(MapRequirementGroup).ToArray(),
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxRequirementGroupView MapRequirementGroup(HostContracts.RequirementGroupDto dto)
            => new(
                dto.GroupKey,
                dto.DisplayName,
                dto.Role.ToString(),
                dto.ActivationConditionJson,
                dto.Requirements.Select(MapRequirement).ToArray(),
                dto.RequiredCapabilities);

        private static OdmNxTestItemRequirementView MapRequirement(HostContracts.TestItemParameterRequirementDto dto)
            => new(
                dto.ParamName,
                dto.IsRequired,
                dto.MissingPolicy.ToString(),
                dto.DefaultValue,
                dto.SourcePreference,
                dto.IsSealed,
                dto.SourcePrecedence.Select(item => item.ToString()).ToArray(),
                dto.IsEligibleAsCondition);

        private static OdmNxStandardFamilyView MapStandardFamily(HostContracts.StandardFamilyDto dto)
            => new(
                dto.StandardFamilyId,
                dto.Code,
                dto.Name,
                dto.Description,
                dto.RuleSetRef,
                dto.Status.ToString(),
                dto.ProvidedCapabilities,
                dto.ProvidedParameters.Select(MapContribution).ToArray(),
                dto.SourcePriority,
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxStandardView MapStandard(HostContracts.StandardDto dto)
            => new(
                dto.StandardId,
                dto.StandardCode,
                dto.Name,
                dto.Description,
                dto.FamilyId,
                dto.RuleSetRef,
                dto.Status.ToString(),
                dto.ProvidedCapabilities,
                dto.ProvidedParameters.Select(MapContribution).ToArray(),
                dto.SourcePriority,
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxContributionView MapContribution(HostContracts.StandardParameterContributionDto dto)
            => new(
                dto.ParamName,
                dto.IsDefaultProducer,
                dto.Priority,
                dto.RequiredInputs,
                dto.IsSealed,
                dto.IsEligibleAsCondition);

        private static OdmNxBuyerView MapBuyer(HostContracts.BuyerDto dto)
            => new(
                dto.BuyerId,
                dto.Code,
                dto.Name,
                dto.Description,
                dto.Status.ToString(),
                dto.DefaultPackageSelectionPolicy.ToString(),
                dto.Packages.Select(MapBuyerPackage).ToArray(),
                dto.ManualPolicies.Select(MapManualPolicy).ToArray(),
                dto.CreatedAtUtc,
                dto.UpdatedAtUtc);

        private static OdmNxBuyerPackageView MapBuyerPackage(HostContracts.BuyerPackageDto dto)
            => new(
                dto.PackageId,
                dto.MenuName,
                dto.PackageCode,
                dto.Version,
                dto.Status.ToString(),
                dto.Lines.Select(MapPackageLine).ToArray());

        private static OdmNxPackageLineView MapPackageLine(HostContracts.PackageItemLineDto dto)
            => new(
                dto.LineId,
                dto.TestItemId,
                dto.StandardFamilyId,
                dto.StandardId,
                dto.RuleSetRef,
                dto.Priority,
                dto.IsDefault,
                dto.Description);

        private static OdmNxBuyerManualPolicyView MapManualPolicy(HostContracts.BuyerManualPolicyDto dto)
            => new(
                dto.PolicyKey,
                dto.PolicyType.ToString(),
                dto.RuleSetRef,
                dto.TargetScope,
                dto.TargetParameters,
                dto.IsEnabled);
    }
}

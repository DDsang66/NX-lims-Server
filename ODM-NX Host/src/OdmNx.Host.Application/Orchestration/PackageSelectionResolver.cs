using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Domain.Aggregates.Buyers;
using OdmNx.Host.Domain.Enums;
using OdmNx.Host.Domain.Primitives;
using OdmNx.Host.Domain.ValueObjects;

namespace OdmNx.Host.Application.Orchestration;

/// <summary>
/// 套餐选择解析器：按买家配置与中性显式选择输入，基于买家声明的策略
/// （ConflictError / ExplicitPick / Priority / EquivalentDedupe）确定本次套餐行；
/// 不静默取第一个，无法裁决时返回 <see cref="HostErrorCodes.ConfigurationConflict"/>。
/// </summary>
public sealed class PackageSelectionResolver : IPackageSelectionResolver
{
    private readonly IBuyerRepository _buyers;
    private readonly IStandardRepository _standards;

    /// <summary>注入买家与标准仓储（标准用于解析标准族匹配）。</summary>
    public PackageSelectionResolver(IBuyerRepository buyers, IStandardRepository standards)
    {
        _buyers = buyers ?? throw new ArgumentNullException(nameof(buyers));
        _standards = standards ?? throw new ArgumentNullException(nameof(standards));
    }

    /// <summary>解析本次求值的套餐选择。</summary>
    public async Task<Result<PackageSelectionResolution>> ResolveAsync(
        EvaluationRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Fail(HostErrorCodes.InvalidRequest, "Evaluation request is required.");

        try
        {
            var testItemId = TestItemId.Create(request.TestItemId);
            var standardIds = new List<StandardId>();
            var seenStandards = new HashSet<StandardId>();
            foreach (var rawStandardId in request.StandardIds ?? Array.Empty<string>())
            {
                var standardId = StandardId.Create(rawStandardId);
                if (seenStandards.Add(standardId))
                    standardIds.Add(standardId);
            }

            if (request.PackageSelections is null)
                return Fail(HostErrorCodes.InvalidRequest, "Package selections must not be null.");

            if (string.IsNullOrWhiteSpace(request.BuyerId))
            {
                if (request.PackageSelections.Count > 0)
                {
                    return Fail(
                        HostErrorCodes.InvalidRequest,
                        "Package selections require a buyer id.");
                }

                return Result<PackageSelectionResolution>.Ok(
                    new PackageSelectionResolution(
                        Array.Empty<PackageSelectionDecision>(),
                        Array.Empty<EvaluationDiagnostic>()));
            }

            var buyerId = BuyerId.Create(request.BuyerId);
            var buyer = await _buyers.GetByIdAsync(buyerId, cancellationToken);
            if (buyer is null)
                return Fail(HostErrorCodes.NotFound, $"Buyer '{buyerId.Value}' was not found.");

            var familyIds = await ResolveFamilyIdsAsync(standardIds, cancellationToken);

            if (request.PackageSelections.Count > 0)
            {
                return await ResolveExplicitAsync(
                    buyer,
                    testItemId,
                    standardIds,
                    familyIds,
                    request.PackageSelections,
                    cancellationToken);
            }

            return ResolveAutomatic(buyer, testItemId, standardIds, familyIds);
        }
        catch (DomainException ex)
        {
            var code = ex.Code switch
            {
                "PACKAGE_SELECTION_PACKAGE_NOT_FOUND" or "PACKAGE_SELECTION_LINE_NOT_FOUND" => HostErrorCodes.NotFound,
                "PACKAGE_SELECTION_PACKAGE_NOT_ACTIVE" or "PACKAGE_SELECTION_LINE_TARGET_MISMATCH" => HostErrorCodes.DomainRuleViolation,
                _ => HostErrorCodes.InvalidRequest
            };
            return Result<PackageSelectionResolution>.Fail(
                code,
                ex.Message,
                ex.Code is null ? null : new[] { ex.Code });
        }
    }

    private async Task<Result<PackageSelectionResolution>> ResolveExplicitAsync(
        Buyer buyer,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        HashSet<StandardFamilyId> familyIds,
        IReadOnlyList<PackageSelectionInput> inputs,
        CancellationToken cancellationToken)
    {
        var decisions = new List<PackageSelectionDecision>();
        foreach (var input in inputs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (input is null || string.IsNullOrWhiteSpace(input.PackageId))
                throw new DomainException("Package id must not be empty.", "PACKAGE_SELECTION_PACKAGE_EMPTY");

            var packageId = BuyerPackageId.Create(input.PackageId);
            var package = buyer.FindPackage(packageId);
            if (package is null)
            {
                throw new DomainException(
                    $"Package '{packageId.Value}' was not found in buyer '{buyer.Id.Value}'.",
                    "PACKAGE_SELECTION_PACKAGE_NOT_FOUND");
            }

            if (package.Status != ScopeStatus.Active)
            {
                throw new DomainException(
                    $"Package '{packageId.Value}' is not active (status: {package.Status}).",
                    "PACKAGE_SELECTION_PACKAGE_NOT_ACTIVE");
            }

            if (!string.IsNullOrWhiteSpace(input.LineId))
            {
                var lineId = BuyerPackageLineId.Create(input.LineId);
                var line = package.Lines.FirstOrDefault(item => item.LineId.Equals(lineId));
                if (line is null)
                {
                    throw new DomainException(
                        $"Package line '{lineId.Value}' was not found in package '{packageId.Value}'.",
                        "PACKAGE_SELECTION_LINE_NOT_FOUND");
                }

                if (!MatchesRequest(line, testItemId, standardIds, familyIds))
                {
                    throw new DomainException(
                        $"Package line '{lineId.Value}' does not target the requested test item or standards.",
                        "PACKAGE_SELECTION_LINE_TARGET_MISMATCH");
                }

                decisions.Add(ToDecision(package, line, "Explicit"));
                continue;
            }

            var matchingLines = package.Lines
                .Where(line => MatchesRequest(line, testItemId, standardIds, familyIds))
                .OrderBy(line => line.LineId.Value, StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (matchingLines.Count == 0)
            {
                throw new DomainException(
                    $"Package '{packageId.Value}' has no line targeting the requested test item or standards.",
                    "PACKAGE_SELECTION_LINE_NOT_FOUND");
            }

            decisions.AddRange(matchingLines.Select(line => ToDecision(package, line, "Explicit")));
        }

        // 同一包/行被重复选择时去重，保留首次顺序。
        var distinct = decisions
            .GroupBy(item => (item.PackageId.ToLowerInvariant(), item.PackageLineId?.ToLowerInvariant()))
            .Select(group => group.First())
            .ToArray();

        return Result<PackageSelectionResolution>.Ok(
            new PackageSelectionResolution(distinct, Array.Empty<EvaluationDiagnostic>()));
    }

    private static Result<PackageSelectionResolution> ResolveAutomatic(
        Buyer buyer,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        HashSet<StandardFamilyId> familyIds)
    {
        var candidates = buyer.Packages
            .Where(package => package.Status == ScopeStatus.Active)
            .Select(package => new PackageCandidate(
                package,
                package.Lines
                    .Where(line => MatchesRequest(line, testItemId, standardIds, familyIds))
                    .OrderBy(line => line.LineId.Value, StringComparer.OrdinalIgnoreCase)
                    .ToList()))
            .Where(candidate => candidate.MatchingLines.Count > 0)
            .OrderBy(candidate => candidate.Package.PackageId.Value, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (candidates.Count == 0)
        {
            return Result<PackageSelectionResolution>.Ok(
                new PackageSelectionResolution(
                    Array.Empty<PackageSelectionDecision>(),
                    Array.Empty<EvaluationDiagnostic>()));
        }

        if (candidates.Count == 1)
        {
            return Result<PackageSelectionResolution>.Ok(
                SelectionResult(candidates[0], "BuyerPackageDefault"));
        }

        var packageIds = string.Join(", ", candidates.Select(candidate => candidate.Package.PackageId.Value));
        switch (buyer.DefaultPackageSelectionPolicy)
        {
            case PackageSelectionPolicyMode.ConflictError:
                return Result<PackageSelectionResolution>.Fail(
                    HostErrorCodes.ConfigurationConflict,
                    $"Multiple active packages {packageIds} provide the requested test item/standard; explicit package selection is required.",
                    candidates.Select(candidate => candidate.Package.PackageId.Value).ToArray());

            case PackageSelectionPolicyMode.ExplicitPick:
                return Result<PackageSelectionResolution>.Fail(
                    HostErrorCodes.ConfigurationConflict,
                    $"Buyer '{buyer.Id.Value}' requires an explicit package package/line selection (candidates: {packageIds}).",
                    candidates.Select(candidate => candidate.Package.PackageId.Value).ToArray());

            case PackageSelectionPolicyMode.Priority:
                return ResolveByPriority(candidates, packageIds);

            case PackageSelectionPolicyMode.EquivalentDedupe:
                return ResolveByEquivalentDedupe(candidates, packageIds);

            default:
                return Result<PackageSelectionResolution>.Fail(
                    HostErrorCodes.DomainRuleViolation,
                    $"Unsupported package selection policy '{buyer.DefaultPackageSelectionPolicy}'.");
        }
    }

    private static Result<PackageSelectionResolution> ResolveByPriority(
        IReadOnlyList<PackageCandidate> candidates,
        string packageIds)
    {
        var minPriority = candidates
            .SelectMany(candidate => candidate.MatchingLines)
            .Select(line => line.Priority ?? int.MaxValue)
            .Min();

        var bestCandidates = candidates
            .Where(candidate => candidate.MatchingLines.Any(line => (line.Priority ?? int.MaxValue) == minPriority))
            .ToList();
        var bestPackages = bestCandidates
            .Select(candidate => candidate.Package.PackageId.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (bestPackages.Count != 1)
        {
            return Result<PackageSelectionResolution>.Fail(
                HostErrorCodes.ConfigurationConflict,
                $"Multiple packages tie at best priority {minPriority} (candidates: {packageIds}).",
                bestPackages.ToArray());
        }

        var winner = bestCandidates[0];
        var bestLines = winner.MatchingLines
            .Where(line => (line.Priority ?? int.MaxValue) == minPriority)
            .ToList();
        return Result<PackageSelectionResolution>.Ok(
            new PackageSelectionResolution(
                bestLines.Select(line => ToDecision(winner.Package, line, "Priority")).ToArray(),
                Array.Empty<EvaluationDiagnostic>()));
    }

    private static Result<PackageSelectionResolution> ResolveByEquivalentDedupe(
        IReadOnlyList<PackageCandidate> candidates,
        string packageIds)
    {
        var signatures = candidates.Select(BuildSignature).ToList();
        if (signatures.Any(signature => !string.Equals(signature, signatures[0], StringComparison.Ordinal)))
        {
            return Result<PackageSelectionResolution>.Fail(
                HostErrorCodes.ConfigurationConflict,
                $"Packages {packageIds} are not equivalent for the requested targets and cannot be deduplicated.",
                candidates.Select(candidate => candidate.Package.PackageId.Value).ToArray());
        }

        return Result<PackageSelectionResolution>.Ok(
            SelectionResult(candidates[0], "EquivalentDedupe"));
    }

    private static string BuildSignature(PackageCandidate candidate)
        => string.Join(
            "|",
            candidate.MatchingLines
                .OrderBy(line => line.LineId.Value, StringComparer.OrdinalIgnoreCase)
                .Select(line => string.Join(
                    ";",
                    line.TestItemId?.Value.ToLowerInvariant() ?? string.Empty,
                    line.StandardId?.Value.ToLowerInvariant() ?? string.Empty,
                    line.StandardFamilyId?.Value.ToLowerInvariant() ?? string.Empty,
                    line.RuleSetRef?.ToLowerInvariant() ?? string.Empty,
                    line.Priority?.ToString() ?? string.Empty,
                    line.IsDefault ? "1" : "0")));

    private static PackageSelectionResolution SelectionResult(PackageCandidate candidate, string selectedBy)
        => new(
            candidate.MatchingLines.Select(line => ToDecision(candidate.Package, line, selectedBy)).ToArray(),
            Array.Empty<EvaluationDiagnostic>());

    private static PackageSelectionDecision ToDecision(BuyerPackage package, PackageItemLine line, string selectedBy)
        => new(
            package.PackageId.Value,
            package.Version,
            line.LineId.Value,
            package.MenuName,
            line.RuleSetRef,
            line.Priority,
            line.IsDefault,
            selectedBy,
            line.TestItemId?.Value);

    private static bool MatchesRequest(
        PackageItemLine line,
        TestItemId testItemId,
        IReadOnlyList<StandardId> standardIds,
        HashSet<StandardFamilyId> familyIds)
    {
        if (line.TestItemId is not null && line.TestItemId.Equals(testItemId))
            return true;

        if (line.StandardId is not null && standardIds.Any(id => id.Equals(line.StandardId)))
            return true;

        if (line.StandardFamilyId is not null && familyIds.Contains(line.StandardFamilyId))
            return true;

        return false;
    }

    private async Task<HashSet<StandardFamilyId>> ResolveFamilyIdsAsync(
        IReadOnlyList<StandardId> standardIds,
        CancellationToken cancellationToken)
    {
        var familyIds = new HashSet<StandardFamilyId>();
        foreach (var standardId in standardIds)
        {
            var standard = await _standards.GetByIdAsync(standardId, cancellationToken);
            if (standard?.FamilyId is not null)
                familyIds.Add(standard.FamilyId);
        }

        return familyIds;
    }

    private static Result<PackageSelectionResolution> Fail(string code, string message)
        => Result<PackageSelectionResolution>.Fail(code, message);

    private sealed record PackageCandidate(BuyerPackage Package, IReadOnlyList<PackageItemLine> MatchingLines);
}

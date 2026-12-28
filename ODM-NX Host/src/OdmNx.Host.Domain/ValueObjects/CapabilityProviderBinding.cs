namespace OdmNx.Host.Domain.ValueObjects;

/// <summary>
/// 能力槽位到提供者作用域的绑定声明：
/// 表达“某个能力（如 PreWashProcedure）优先由哪个作用域提供者（Standard/StandardFamily/ProcedureProfile）产出”。
/// </summary>
public sealed record CapabilityProviderBinding(string Capability, string ProviderReference)
{
    /// <summary>能力名最大长度。</summary>
    public const int CapabilityMaxLength = 64;

    /// <summary>提供者引用最大长度。</summary>
    public const int ProviderReferenceMaxLength = 160;

    /// <summary>归一化单个能力名。</summary>
    public static string NormalizeCapability(string? capability)
    {
        if (string.IsNullOrWhiteSpace(capability))
            throw new Primitives.DomainException("Capability name must not be empty.", "CAPABILITY_EMPTY");

        var trimmed = capability.Trim();
        if (trimmed.Length > CapabilityMaxLength)
            throw new Primitives.DomainException(
                $"Capability name length must not exceed {CapabilityMaxLength} characters.",
                "CAPABILITY_NAME_TOO_LONG");

        return trimmed;
    }

    /// <summary>归一化提供者引用（形如 Standard:ISO-6330 / ProcedureProfile:Miele）。</summary>
    public static string NormalizeProviderReference(string? providerReference)
    {
        if (string.IsNullOrWhiteSpace(providerReference))
            throw new Primitives.DomainException("Provider reference must not be empty.", "CAPABILITY_PROVIDER_REFERENCE_EMPTY");

        var trimmed = providerReference.Trim();
        if (trimmed.Length > ProviderReferenceMaxLength)
            throw new Primitives.DomainException(
                $"Provider reference length must not exceed {ProviderReferenceMaxLength} characters.",
                "CAPABILITY_PROVIDER_REFERENCE_TOO_LONG");

        return trimmed;
    }

    /// <summary>归一化能力名集合：去空白、限长、忽略大小写去重。</summary>
    public static List<string> NormalizeCapabilities(IEnumerable<string>? capabilities)
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (capabilities is null)
            return result;

        foreach (var capability in capabilities)
        {
            var normalized = NormalizeCapability(capability);
            if (seen.Add(normalized))
                result.Add(normalized);
        }

        return result;
    }

    /// <summary>归一化能力-提供者绑定集合；同一能力只能出现一次（忽略大小写）。</summary>
    public static List<CapabilityProviderBinding> NormalizeBindings(
        IEnumerable<CapabilityProviderBinding>? bindings)
    {
        var result = new List<CapabilityProviderBinding>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (bindings is null)
            return result;

        foreach (var binding in bindings)
        {
            if (binding is null)
                throw new Primitives.DomainException("Capability binding must not be null.", "CAPABILITY_BINDING_NULL");

            var normalized = new CapabilityProviderBinding(
                NormalizeCapability(binding.Capability),
                NormalizeProviderReference(binding.ProviderReference));
            if (!seen.Add(normalized.Capability))
            {
                throw new Primitives.DomainException(
                    $"Capability '{normalized.Capability}' has duplicate provider bindings.",
                    "CAPABILITY_BINDING_DUPLICATE");
            }

            result.Add(normalized);
        }

        return result;
    }
}

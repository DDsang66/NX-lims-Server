namespace NX_lims_Softlines_Command_System.src.Application.Contract.DTOs.OdmNxConfiguration
{
    public sealed record OdmNxDemoSeedStep(
        string Step,
        string Status,
        string? Message = null);

    public sealed record OdmNxDemoSeedReport(
        bool Success,
        IReadOnlyList<OdmNxDemoSeedStep> Steps,
        string? PillingRuleSetReference,
        string? SuggestedExchangeRequestJson);
}

using OdmNx.Host.Application.Contracts;
using OdmNx.Host.Application.Interfaces;
using OdmNx.Host.Authoring.Compilers;
using OdmNx.Host.Authoring.Contracts;
using OdmNx.Host.Domain.Enums;

namespace OdmNx.Host.Application.Services;

/// <summary>条件编写应用服务：包装 Authoring 条件编译器并输出稳定 Application DTO。</summary>
public sealed class ConditionAuthoringApplicationService : IConditionAuthoringApplicationService
{
    private readonly IConditionAuthoringCompiler _compiler;

    /// <summary>注入条件编译器。</summary>
    public ConditionAuthoringApplicationService(IConditionAuthoringCompiler compiler)
    {
        _compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
    }

    /// <inheritdoc />
    public Task<Result<ConditionCompilationDto>> CompileAsync(
        CompileConditionCommand command,
        CancellationToken cancellationToken = default)
    {
        if (command is null)
            return Task.FromResult(Result<ConditionCompilationDto>.Fail(
                HostErrorCodes.InvalidRequest,
                "Compile condition command is required."));
        if (!Enum.IsDefined(command.Format))
            return Task.FromResult(Result<ConditionCompilationDto>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Authoring source format '{command.Format}' is invalid."));

        var format = command.Format switch
        {
            AuthoringSourceFormat.CanonicalJson => RuleAuthoringFormat.CanonicalJson,
            AuthoringSourceFormat.StructuredDtoJson => RuleAuthoringFormat.StructuredDtoJson,
            AuthoringSourceFormat.Dsl => RuleAuthoringFormat.Dsl,
            _ => (RuleAuthoringFormat?)null
        };
        if (format is null)
            return Task.FromResult(Result<ConditionCompilationDto>.Fail(
                HostErrorCodes.InvalidRequest,
                $"Authoring source format '{command.Format}' is not supported for condition compilation."));

        var result = _compiler.Compile(new ConditionAuthoringRequest
        {
            Format = format.Value,
            SourceText = command.SourceText
        });
        var diagnostics = result.Diagnostics.Select(item => new RuleAuthoringDiagnosticDto(
            item.Code,
            item.Severity.ToString(),
            item.Message,
            item.Line,
            item.Column,
            item.Path,
            item.RuleId)).ToArray();
        return Task.FromResult(Result<ConditionCompilationDto>.Ok(new ConditionCompilationDto(
            result.IsValid,
            result.ConditionJson,
            result.Description,
            diagnostics)));
    }
}

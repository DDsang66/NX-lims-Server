using NX_lims_Softlines_Command_System.src.Domain.Share.DependencyInject;

namespace NX_lims_Softlines_Command_System.src.Application.Interface.StandardPdfContext;

/// <summary>从标准 PDF 的文字层自动识别条款号。</summary>
public interface IPdfClauseExtractor : IScopedDependency
{
    List<ExtractedPdfClause> Extract(string physicalPath);
}

public record ExtractedPdfClause(string ClauseNo, string? Title, int PageNo, int Level);

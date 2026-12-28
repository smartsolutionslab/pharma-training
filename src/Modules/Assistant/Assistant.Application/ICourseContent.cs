using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>Editorial's published course content, searched as the caller (#616 D10, D11).</summary>
public interface ICourseContent
{
    /// <summary>The passages nearest to the question, in Editorial's order.</summary>
    Task<Result<AssistantCourseContentDto>> SearchAsync(
        SearchQuestion question,
        CancellationToken cancellationToken);
}

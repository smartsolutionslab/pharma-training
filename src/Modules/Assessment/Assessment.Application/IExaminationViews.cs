using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>The examinations' views, as the inline projection keeps them; implemented in Assessment's Infrastructure project over its event store.</summary>
public interface IExaminationViews
{
    /// <summary>The examination as its view saw it open; none where there is no view, or only the blank one of a stream older than the projection.</summary>
    Task<ViewedExamination?> FindAsync(
        ExaminationIdentifier id,
        CancellationToken cancellationToken);
}

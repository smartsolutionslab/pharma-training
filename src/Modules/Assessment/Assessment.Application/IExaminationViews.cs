using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>The examinations' views, as the inline projection keeps them; implemented in Assessment's Infrastructure project over its event store.</summary>
public interface IExaminationViews
{
    Task<ExaminationView?> FindAsync(
        ExaminationIdentifier id,
        CancellationToken cancellationToken);
}

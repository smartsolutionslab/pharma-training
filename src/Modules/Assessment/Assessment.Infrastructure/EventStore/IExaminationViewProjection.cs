using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>
/// What an examination's view does with each of the examination's events, as Marten's conventions call them: the
/// first event creates the view, every later one changes it. A new event of the examination gets its step here, so the
/// projection does not compile until it follows it.
/// </summary>
public interface IExaminationViewProjection
{
    ExaminationView Create(ExaminationOpened opened);

    void Apply(
        AttemptStarted started,
        ExaminationView view);

    void Apply(
        QuestionAnswered answered,
        ExaminationView view);

    void Apply(
        AttemptSubmitted submitted,
        ExaminationView view);

    void Apply(
        ExaminationUnlocked unlocked,
        ExaminationView view);

    void Apply(
        ExaminationPassed passed,
        ExaminationView view);

    void Apply(
        ExaminationExhausted exhausted,
        ExaminationView view);
}

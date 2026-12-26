using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

/// <summary>
/// An examination's view as Marten builds it inline: the stream's first event through the projection's <c>Create</c>,
/// every later one through its <c>Apply</c>. <see cref="ProjectOnto"/> folds events onto a view that already exists, such
/// as the blank one Marten makes for a stream that existed before the projection.
/// </summary>
internal static class ExaminationViews
{
    public static ExaminationView Project(IEnumerable<IDomainEvent> stream)
    {
        var events = stream.ToList();
        if (events is not [ExaminationOpened opened, ..])
        {
            throw new InvalidOperationException("The stream does not start with the examination opening.");
        }

        return ProjectOnto(new ExaminationViewProjection().Create(opened), events.Skip(1));
    }

    public static ExaminationView ProjectOnto(
        ExaminationView view,
        IEnumerable<IDomainEvent> events)
    {
        var projection = new ExaminationViewProjection();
        foreach (var domainEvent in events)
        {
            switch (domainEvent)
            {
                case AttemptStarted started:
                    projection.Apply(started, view);
                    break;
                case QuestionAnswered answered:
                    projection.Apply(answered, view);
                    break;
                case AttemptSubmitted submitted:
                    projection.Apply(submitted, view);
                    break;
                case ExaminationUnlocked unlocked:
                    projection.Apply(unlocked, view);
                    break;
                case ExaminationPassed passed:
                    projection.Apply(passed, view);
                    break;
                case ExaminationExhausted exhausted:
                    projection.Apply(exhausted, view);
                    break;
                default:
                    throw new InvalidOperationException($"The view knows no {domainEvent.GetType().Name} after the opening.");
            }
        }

        return view;
    }
}

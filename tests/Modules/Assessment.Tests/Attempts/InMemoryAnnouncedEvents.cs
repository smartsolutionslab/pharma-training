using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// The markers of the stored events Assessment announced (#277), in memory. Each one added is recorded in the steps the
/// aggregate store and <see cref="RecordingAssessmentUnitOfWork"/> share, so a test sees that the marker is added before
/// the commit that carries its announcement: committing the module's unit of work stores both together, and a commit
/// that lost its race drops them together.
/// </summary>
internal sealed class InMemoryAnnouncedEvents(List<string> steps) : IAnnouncedEvents
{
    public const string Marked = "mark";

    private readonly List<AnnouncedEvent> uncommitted = [];

    public List<AnnouncedEvent> Added { get; } = [];

    public void Add(AnnouncedEvent announced)
    {
        Added.Add(announced);
        uncommitted.Add(announced);
        steps.Add(Marked);
    }

    /// <summary>The unit of work committed: the markers added so far are stored.</summary>
    public void Commit() => uncommitted.Clear();

    /// <summary>The unit of work's commit lost its race: the markers added since its last commit are gone with it.</summary>
    public void RollBack()
    {
        Added.RemoveAll(uncommitted.Contains);
        uncommitted.Clear();
    }
}

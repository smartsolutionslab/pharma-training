using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

/// <summary>
/// The markers of the stored events Learning announced (#277), in memory. Each one added is recorded in
/// <see cref="Steps"/>, which the unit of work shares, so a test sees that the marker is added before the commit that
/// carries its announcement: committing the module's unit of work stores both together. Markers enlisted in the unit of
/// work (#679) are also <see cref="Committed"/> by its commits, and those added since its last commit are dropped by a
/// commit that fails, as the transaction rolls them back with the events and the envelope.
/// </summary>
internal sealed class InMemoryAnnouncedEvents(List<string> steps) : IAnnouncedEvents
{
    public const string Marked = "mark";

    private readonly List<AnnouncedEvent> uncommitted = [];

    /// <summary>Markers enlisted in the unit of work: its commits keep them, and a commit that fails drops them.</summary>
    public InMemoryAnnouncedEvents(InMemoryLearningSessions unitOfWork)
        : this(unitOfWork.Steps)
    {
        unitOfWork.Enlist(this);
    }

    /// <summary>Every marker added, whether a commit kept it or not.</summary>
    public List<AnnouncedEvent> Added { get; } = [];

    /// <summary>The markers a commit of the unit of work kept, in the order they were added; only enlisted markers are ever committed.</summary>
    public List<AnnouncedEvent> Committed { get; } = [];

    public void Add(AnnouncedEvent announced)
    {
        Added.Add(announced);
        uncommitted.Add(announced);
        steps.Add(Marked);
    }

    /// <summary>The unit of work committed: the markers added since its last commit are stored with it.</summary>
    public void Commit()
    {
        Committed.AddRange(uncommitted);
        uncommitted.Clear();
    }

    /// <summary>The unit of work's commit failed: the markers added since its last commit are gone with it.</summary>
    public void RollBack() => uncommitted.Clear();
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Domain;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>
/// The record of one return of a course version to draft: who returned it, under which name, when and why. Only
/// <see cref="CourseVersion.ReturnToDraft"/> makes one, and once stored it never changes; a later return is a record of
/// its own. It is stored beside the version, not loaded with it (ADR 0013).
/// </summary>
public sealed class CourseVersionReturn : Entity<CourseVersionReturnIdentifier>
{
    internal CourseVersionReturn(
        CourseVersionReturnIdentifier id,
        CourseVersionIdentifier version,
        PersonIdentifier returnedBy,
        ReviewerName? returnedByName,
        Timestamp returnedAt,
        ReturnReason reason)
        : base(id)
    {
        Version = version;
        ReturnedBy = returnedBy;
        ReturnedByName = returnedByName;
        ReturnedAt = returnedAt;
        Reason = reason;
    }

    /// <summary>For EF Core, which sets the rest through the backing fields.</summary>
    private CourseVersionReturn(CourseVersionReturnIdentifier id)
        : base(id)
    {
    }

    public CourseVersionIdentifier Version => field ?? throw NotLoaded();

    public PersonIdentifier ReturnedBy => field ?? throw NotLoaded();

    /// <summary>
    /// The returning editor's display name as the token carried it at return time (#220), a historical record; null on
    /// returns stored before names were kept, and for an editor who is erased (#115).
    /// </summary>
    public ReviewerName? ReturnedByName { get; }

    public Timestamp ReturnedAt => field ?? throw NotLoaded();

    public ReturnReason Reason => field ?? throw NotLoaded();

    private static InvalidOperationException NotLoaded() =>
        new("The return was read before EF Core had set it: a stored return has a value here.");
}

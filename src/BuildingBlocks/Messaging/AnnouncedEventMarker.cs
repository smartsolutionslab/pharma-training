namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

/// <summary>
/// The marker a module writes in the commit of each announcement of a stored event (#277, docs/adr/0016), in its
/// <c>announced_events</c>, for the sweeps of a release before #732. Such a sweep takes a unique violation of its primary
/// key, by name, to mean that another writer announced the event first.
/// </summary>
public static class AnnouncedEventMarker
{
    /// <summary>The primary key of <c>announced_events</c>, (stream_id, stream_version), in every module.</summary>
    public const string PrimaryKey = "pk_announced_events";
}

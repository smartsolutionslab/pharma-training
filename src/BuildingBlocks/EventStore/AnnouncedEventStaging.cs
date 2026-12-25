namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// Puts the marker of an announced event (#277, docs/adr/0016) into the transaction that commits the announcement: the
/// module's unit of work commits what is staged together with the integration events. So a marker exists exactly when the
/// announcement was committed, and of two writers that announce one event the marker's primary key rolls one back with
/// its announcement.
/// </summary>
public static class AnnouncedEventStaging
{
    extension(MartenStagedEvents staged)
    {
        /// <param name="schema">The module's schema, a constant of its own (<c>&lt;Module&gt;DbContext.Schema</c>), never input.</param>
        public void StageAnnounced(
            string schema,
            Guid streamId,
            long streamVersion,
            DateTimeOffset announcedAt)
        {
            Ensure.That(staged).IsNotNull();
            Ensure.That(schema).IsNotNullOrWhiteSpace();

            staged.Stage(session => session.QueueSqlCommand(
                $"insert into {schema}.announced_events (stream_id, stream_version, announced_at) values (?, ?, ?)",
                streamId,
                streamVersion,
                announcedAt.ToUniversalTime()));
        }
    }
}

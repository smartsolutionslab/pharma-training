namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;

/// <summary>
/// Puts the marker of an announced event (#277, docs/adr/0016) into the transaction that commits the announcement: the
/// module's unit of work commits what is staged together with the integration events. Only the sweeps of a release before
/// #732 read it, beside this one or after a rollback, and announce nothing that has one.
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

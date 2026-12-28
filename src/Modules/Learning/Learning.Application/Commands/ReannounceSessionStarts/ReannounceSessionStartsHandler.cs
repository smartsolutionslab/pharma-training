using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.IntegrationEvents;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Commands.ReannounceSessionStarts;

/// <summary>
/// One pass of Learning's announcement sweep of session starts (#679, docs/adr/0016). A start stores the new session's
/// stream before it commits the announcement; a crash or failure in between leaves the session stored and never
/// announced, and a resume announces nothing. Every stored SessionStarted without a marker, stored between the lookback
/// and the grace period ago, is announced as the start would have announced it (LearningSessionStartedV1, the same
/// mapping), oldest first and at most a batch a pass, each with its marker, keyed on the stream the event is stored in,
/// in a commit of its own, and logged as a Warning naming the stream and version. One that cannot be read or mapped is
/// skipped, and the pass reads on past it: it reads a page of a batch at a time, each after the last event it read,
/// until it has announced a batch, reached the end of the window or read AnnouncementSweepSettings.MostPagesPerPass
/// pages (#337). The pass then logs one Warning for all it skipped, naming how many, the first and the last, and the
/// first failure's type (#360). Of two writers that announce the same start (a replica's sweep, the late start), the
/// marker's primary key lets one commit through; the other throws, and the hosted service logs it. The pass has no
/// failure of its own: anything else throws. The pass itself is <see cref="AnnouncementSweepPass"/>, which Assessment's
/// sweeps run too (#307).
/// </summary>
public sealed class ReannounceSessionStartsHandler(
    IUnannouncedSessionStarts unannounced,
    IAnnouncedEvents announced,
    ILearningUnitOfWork unitOfWork,
    [FromKeyedServices(typeof(ReannounceSessionStarts))] AnnouncementSweepSettings settings,
    TimeProvider time,
    ILogger<ReannounceSessionStartsHandler> logger)
    : ICommandHandler<ReannounceSessionStarts, Result<Unit>>
{
    private const string EventType = nameof(Domain.LearningSessions.Events.SessionStarted);

    public async Task<Result<Unit>> HandleAsync(
        ReannounceSessionStarts command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var pass = new AnnouncementSweepPass(EventType, unitOfWork, Mark, settings, time, logger);
        await pass.RunAsync(FindAsync, AnnouncementOfAsync, cancellationToken);
        return Unit.Value;
    }

    /// <summary>The announcement of a stored session start: LearningSessionStartedV1, the start's own mapping.</summary>
    private async Task<SweptEvent> AnnouncementOfAsync(
        UnannouncedEvent stored,
        CancellationToken cancellationToken)
    {
        var started = await unannounced.LoadAsync(stored, cancellationToken);
        return SweptEvents.Announce(started.ToIntegrationEvent());
    }

    private void Mark(
        UnannouncedEvent stored,
        DateTimeOffset announcedAt) => announced.Add(stored.ToAnnouncedEvent(announcedAt));

    private Task<IReadOnlyList<UnannouncedEvent>> FindAsync(
        DateTimeOffset storedFrom,
        DateTimeOffset storedUntil,
        long after,
        int limit,
        CancellationToken cancellationToken) =>
        unannounced.FindAsync(
            storedFrom.ToTimestamp(),
            storedUntil.ToTimestamp(),
            after.ToEventSequence(),
            limit.ToEventLimit(),
            cancellationToken);
}

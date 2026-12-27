using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>
/// Learning stores a session's events and announces them in one transaction (docs/adr/0016), so nothing has to look for
/// a stored event whose announcement was lost: an append that rolls back sends nothing, one that commits sends its event
/// once. The module's own event store and unit of work, on its migrated database, with Wolverine's storage.
/// </summary>
public sealed class LearningAnnouncementCommitTests(ApplicationDatabase database)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    private string LearningDatabase => database.ServiceDatabases["learning"];

    [Fact]
    public async Task An_append_that_loses_its_race_rolls_back_and_announces_nothing()
    {
        using var host = await StartLearningAsync();
        var chapter = ChapterId.From(Guid.CreateVersion7());
        var id = await StoreSessionAsync(host, chapter);
        await using var winner = host.Services.CreateAsyncScope();
        await using var loser = host.Services.CreateAsyncScope();
        var winning = await LoadAsync(winner, id);
        var losing = await LoadAsync(loser, id);

        var won = await ReportAsync(winner, winning, chapter, ProgressPercent.From(50));
        var lost = await ReportAsync(loser, losing, chapter, ProgressPercent.Complete);

        (won is Unit).ShouldBeTrue();
        (lost is LostRace race && race is VersionMovedOn).ShouldBeTrue();
        (await CountAnnouncementsAsync(id)).ShouldBe(0);
        await using var after = host.Services.CreateAsyncScope();
        var stored = await LoadAsync(after, id);
        stored.Status.ShouldBe(SessionStatus.InProgress);
        ((IEventSourced)stored).Version.ShouldBe(2);
    }

    [Fact]
    public async Task An_append_that_commits_announces_its_event_once()
    {
        using var host = await StartLearningAsync();
        var chapter = ChapterId.From(Guid.CreateVersion7());
        var id = await StoreSessionAsync(host, chapter);
        await using var scope = host.Services.CreateAsyncScope();
        var session = await LoadAsync(scope, id);

        var committed = await ReportAsync(scope, session, chapter, ProgressPercent.Complete);

        (committed is Unit).ShouldBeTrue();
        (await CountAnnouncementsAsync(id)).ShouldBe(1);
        await using var after = host.Services.CreateAsyncScope();
        (await LoadAsync(after, id)).Status.ShouldBe(SessionStatus.ContentCompleted);
    }

    /// <summary>A session with one text chapter, started and stored; its start is not announced.</summary>
    private static async Task<LearningSessionId> StoreSessionAsync(
        IHost host,
        ChapterId chapter)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var session = LearningSession.Start(
            LearningSessionId.New(),
            PersonId.From(Guid.CreateVersion7()),
            CourseId.From(Guid.CreateVersion7()),
            CourseVersionId.From(Guid.CreateVersion7()),
            textChapters: [chapter],
            pdfChapters: [],
            videoChapters: [],
            Timestamp.From(TimeProvider.System.GetUtcNow()));
        await scope.ServiceProvider.GetRequiredService<ILearningAggregateStore>().SaveAsync(session, CancellationToken);
        await scope.ServiceProvider.GetRequiredService<ILearningUnitOfWork>().CommitAsync(CancellationToken);
        return session.Id;
    }

    private static async Task<LearningSession> LoadAsync(
        AsyncServiceScope scope,
        LearningSessionId id)
    {
        var sessions = scope.ServiceProvider.GetRequiredService<ILearningAggregateStore>();
        return (await sessions.LoadAsync<LearningSession>(id, CancellationToken)).ShouldNotBeNull();
    }

    /// <summary>Stores the progress and publishes each completion it raised, committed together as a report's are.</summary>
    private static async Task<Result<Unit, LostRace>> ReportAsync(
        AsyncServiceScope scope,
        LearningSession session,
        ChapterId chapter,
        ProgressPercent progress)
    {
        var recorded = session.RecordProgress(
            chapter,
            progress,
            duration: null,
            Timestamp.From(TimeProvider.System.GetUtcNow()));
        (recorded is Unit).ShouldBeTrue();
        var completions = ((IEventSourced)session).PendingEvents.OfType<ContentCompleted>().ToList();
        await scope.ServiceProvider.GetRequiredService<ILearningAggregateStore>().SaveAsync(session, CancellationToken);
        var unitOfWork = scope.ServiceProvider.GetRequiredService<ILearningUnitOfWork>();
        foreach (var completion in completions)
        {
            await unitOfWork.PublishAsync(completion.ToIntegrationEvent());
        }

        return await unitOfWork.TryCommitAsync(CancellationToken);
    }

    /// <summary>The announcements that name the session, in Wolverine's inbox and outbox.</summary>
    private async Task<int> CountAnnouncementsAsync(LearningSessionId id)
    {
        await using var context = new LockContext(new DbContextOptionsBuilder<LockContext>().UseNpgsql(LearningDatabase).Options);
        var session = Encoding.UTF8.GetBytes(id.Value.ToString());
        return await context.Database.SqlQuery<int>(
            $"""
            SELECT ((SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE position({session} IN body) > 0)
                  + (SELECT count(*) FROM wolverine.wolverine_outgoing_envelopes WHERE position({session} IN body) > 0))::int AS "Value"
            """).SingleAsync(CancellationToken);
    }

    private Task<IHost> StartLearningAsync() =>
        LearningHost.StartAsync<ContentCompletedV1>(LearningDatabase, [], CancellationToken);
}

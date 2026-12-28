using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Persistence;
using Wolverine;
using Wolverine.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.AdvisoryLocks.Tests;

/// <summary>
/// Learning's erasure of a person writes a tombstone through the module's DbContext and announces the completion. The two
/// are one transaction: a completion announced without its tombstone would let a later membership message store the erased
/// person's data again. The module's own consumer and unit of work, on its migrated database, with Wolverine's storage.
/// </summary>
public sealed class LearningErasureCommitTests(ApplicationDatabase database)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_erasure_whose_tombstone_is_not_committed_is_not_announced()
    {
        var commit = new FailingCommit();
        using var host = await StartLearningAsync(commit);
        var message = Erasure();

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => DeliverAsync(host, message));

        thrown.Message.ShouldBe(FailingCommit.Reason);
        (await StoredAsync(message)).ShouldBe((Tombstones: 0, Announcements: 0));
    }

    [Fact]
    public async Task An_erasure_delivered_again_after_a_failed_commit_stores_its_tombstone_and_is_announced_once()
    {
        var commit = new FailingCommit();
        using var host = await StartLearningAsync(commit);
        var message = Erasure();
        await Should.ThrowAsync<InvalidOperationException>(() => DeliverAsync(host, message));

        commit.Fails = false;
        await DeliverAsync(host, message);

        (await StoredAsync(message)).ShouldBe((Tombstones: 1, Announcements: 1));
    }

    /// <summary>
    /// A learning session's events commit in the event store's transaction and a row in another, so no announcement can be
    /// one transaction with both. No use case of the module asks for it; one that starts to is refused before anything is stored.
    /// </summary>
    [Fact]
    public async Task A_commit_that_mixes_events_rows_and_an_announcement_is_refused_and_stores_nothing()
    {
        using var host = await StartLearningAsync(new FailingCommit { Fails = false });
        var message = Erasure();
        await using var scope = host.Services.CreateAsyncScope();
        var session = LearningSession.Start(
            LearningSessionIdentifier.New(),
            PersonIdentifier.From(message.PersonId),
            CourseIdentifier.From(Guid.CreateVersion7()),
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            textChapters: [ChapterIdentifier.From(Guid.CreateVersion7())],
            pdfChapters: [],
            videoChapters: [],
            Timestamp.From(TimeProvider.System.GetUtcNow()));
        var sessions = scope.ServiceProvider.GetRequiredService<ILearningAggregateStore>();
        await sessions.SaveAsync(session, CancellationToken);
        var tombstone = new ErasedPersonCopy
        {
            PersonId = PersonIdentifier.From(message.PersonId),
            ErasedAt = Timestamp.From(TimeProvider.System.GetUtcNow()),
        };
        scope.ServiceProvider.GetRequiredService<IErasedPersonStore>().Add(tombstone);
        var unitOfWork = scope.ServiceProvider.GetRequiredService<ILearningUnitOfWork>();
        await unitOfWork.PublishAsync(new LearningErasureCompletedV1(message.ErasureId));

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() => unitOfWork.CommitAsync(CancellationToken));

        thrown.Message.ShouldContain("one transaction");
        (await StoredAsync(message)).ShouldBe((Tombstones: 0, Announcements: 0));
        (await sessions.LoadAsync<LearningSession>(session.Id, CancellationToken)).ShouldBeNull();
    }

    private static PersonErasureRequestedV1 Erasure() => new(Guid.CreateVersion7(), Guid.CreateVersion7());

    /// <summary>One delivery: the consumer in a scope of its own, as the host's generated handler runs it.</summary>
    private static async Task DeliverAsync(
        IHost host,
        PersonErasureRequestedV1 message)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var consumer = ActivatorUtilities.CreateInstance<PersonErasureRequestedV1Consumer>(scope.ServiceProvider);
        await consumer.HandleAsync(message, CancellationToken);
    }

    /// <summary>The person's tombstones, and the announcements of the erasure in Wolverine's inbox and outbox.</summary>
    private async Task<(int Tombstones, int Announcements)> StoredAsync(PersonErasureRequestedV1 message)
    {
        await using var context = new LockContext(new DbContextOptionsBuilder<LockContext>().UseNpgsql(LearningDatabase).Options);
        var erasure = Encoding.UTF8.GetBytes(message.ErasureId.ToString());
        var tombstones = await context.Database
            .SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM learning.erased_persons WHERE person_id = {message.PersonId}")
            .SingleAsync(CancellationToken);
        var announcements = await context.Database.SqlQuery<int>(
            $"""
            SELECT ((SELECT count(*) FROM wolverine.wolverine_incoming_envelopes WHERE position({erasure} IN body) > 0)
                  + (SELECT count(*) FROM wolverine.wolverine_outgoing_envelopes WHERE position({erasure} IN body) > 0))::int AS "Value"
            """).SingleAsync(CancellationToken);
        return (tombstones, announcements);
    }

    private string LearningDatabase => database.ServiceDatabases["learning"];

    /// <summary>
    /// Learning as its service host registers it, with a commit that fails. The completion goes to a durable local queue
    /// nothing handles, so what was announced stays readable in Wolverine's storage; no broker, no sweep.
    /// </summary>
    private async Task<IHost> StartLearningAsync(FailingCommit commit)
    {
        var builder = Host.CreateApplicationBuilder();
        IEnumerable<KeyValuePair<string, string?>> initialData = [new("ConnectionStrings:database", LearningDatabase)];
        builder.Configuration.AddInMemoryCollection(initialData);
        var learning = new LearningModule();
        learning.AddServices(builder.Services, builder.Configuration);
        builder.Services.RemoveAll<IHostedService>();
        builder.Services
            .AddDispatcher()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IPersonalMessagePurge>(_ => new PersonalMessagePurge(DatabaseDataSource.For(LearningDatabase)))
            .ConfigureDbContext<LearningDbContext>(options => options.AddInterceptors(commit))
            .AddWolverine(options =>
            {
                options.ApplicationAssembly = typeof(LearningErasureCommitTests).Assembly;
                options.UseRuntimeCompilation();
                options.Discovery.DisableConventionalDiscovery();
                options.PersistModuleMessages(LearningDatabase);
                options.UseEntityFrameworkCoreTransactions();
                options.PublishMessage<LearningErasureCompletedV1>().ToLocalQueue("announced").UseDurableInbox();
            });
        builder.Services.AddEventStoresToMessaging([learning]);
        var host = builder.Build();
        await host.StartAsync(CancellationToken);
        return host;
    }
}

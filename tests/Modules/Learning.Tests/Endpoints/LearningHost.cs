using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server (<see cref="EndpointTestHost"/>), with the real handlers over in-memory
/// stores. It answers what a caller sees of a request the endpoint cannot bind. Learning holds one active member, one
/// person whose membership ended, and one session, of a third person.
/// </summary>
public sealed class LearningHost : EndpointTestHost
{
    private LearningHost(WebApplication app)
        : base(app, "Lena Learner")
    {
    }

    /// <summary>An active member of a pharmacy.</summary>
    public static Guid Member { get; } = Guid.Parse("019ab0c4-0001-7d21-9c4b-2e5f8a1d3b70");

    /// <summary>A person whose only membership ended.</summary>
    public static Guid FormerMember { get; } = Guid.Parse("019ab0c4-0002-7d21-9c4b-2e5f8a1d3b70");

    /// <summary>The session of a person none of the tests signs in as.</summary>
    public static Guid AnothersSession { get; } = Guid.Parse("019ab0c4-0003-7d21-9c4b-2e5f8a1d3b70");

    public static async Task<LearningHost> StartAsync(CancellationToken cancellationToken)
    {
        var sessions = new InMemoryLearningSessions();
        await sessions.StoreAsync(SessionOfAnother());
        var memberships = Memberships();
        var app = await StartApplicationAsync(
            services => services
                .AddLearningApplication()
                .AddLearningApi()
                .AddSingleton(TimeProvider.System)
                .AddSingleton<ICourseVersionCopies>(new InMemoryCourseVersionCopies())
                .AddSingleton<IMembershipCopies>(memberships)
                .AddSingleton<ILearningSessions>(sessions)
                .AddSingleton<ILearningAggregateStore>(sessions)
                .AddSingleton<ILearningUnitOfWork>(sessions)
                .AddSingleton<IAnnouncedEvents>(new InMemoryAnnouncedEvents(sessions))
                .AddSingleton(Substitute.For<IStoredBlobs>())
                .AddSingleton(Substitute.For<IBlobUrls>()),
            endpoints => new LearningModule().MapEndpoints(endpoints),
            cancellationToken);
        return new LearningHost(app);
    }

    /// <summary>Sends the request as the person, or as a token naming none where <paramref name="subject"/> is null.</summary>
    public Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        Guid? subject,
        CancellationToken cancellationToken) =>
        AnswerAsync(method, path, body, subject, null, cancellationToken);

    private static InMemoryMembershipCopies Memberships()
    {
        var memberships = new InMemoryMembershipCopies();
        memberships.Hold(MembershipCopyRows.Started(PersonIdentifier.From(Member)));
        var ended = MembershipCopyRows.Started(PersonIdentifier.From(FormerMember));
        memberships.Hold(ended);
        memberships.Hold(MembershipCopyRows.EndingOf(ended));
        return memberships;
    }

    private static LearningSession SessionOfAnother() =>
        LearningSession.Start(
            LearningSessionIdentifier.From(AnothersSession),
            PersonIdentifier.From(Guid.CreateVersion7()),
            CourseIdentifier.From(Guid.CreateVersion7()),
            CourseVersionIdentifier.From(Guid.CreateVersion7()),
            textChapters: [ChapterIdentifier.From(Guid.CreateVersion7())],
            pdfChapters: [],
            videoChapters: [],
            Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero)));
}

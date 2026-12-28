using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Sessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server, mapped, authorized and answering errors as its service host does, with
/// the real handlers over in-memory stores. It answers what a caller sees of a request the endpoint cannot bind.
/// Learning holds one active member, one person whose membership ended, and one session, of a third person. Copied from
/// Organisation's <c>OrganisationHost</c>.
/// </summary>
public sealed class LearningHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private LearningHost(WebApplication app) => this.app = app;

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
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services
            .AddAuthentication(ClaimsHeaderAuthentication.Name)
            .AddScheme<AuthenticationSchemeOptions, ClaimsHeaderAuthentication>(ClaimsHeaderAuthentication.Name, null);
        builder.Services.AddAuthorization().AddPersonRequirement();
        builder.Services
            .AddErrorResponses()
            .AddDispatcher()
            .AddLearningApplication()
            .AddLearningApi()
            .AddSingleton(TimeProvider.System)
            .AddSingleton<ICourseVersionCopies>(new InMemoryCourseVersionCopies())
            .AddSingleton<IMembershipCopies>(Memberships())
            .AddSingleton<ILearningSessions>(sessions)
            .AddSingleton<ILearningAggregateStore>(sessions)
            .AddSingleton<ILearningUnitOfWork>(sessions)
            .AddSingleton<IAnnouncedEvents>(new InMemoryAnnouncedEvents(sessions))
            .AddSingleton(Substitute.For<IStoredBlobs>())
            .AddSingleton(Substitute.For<IBlobUrls>());
        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseBadRequestResponses();
        app.UseAuthentication();
        app.UseAuthorization();
        new LearningModule().MapEndpoints(app);
        await app.StartAsync(cancellationToken);
        return new LearningHost(app);
    }

    /// <summary>Sends the request as the person, or as a token naming none where <paramref name="subject"/> is null.</summary>
    public async Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        Guid? subject,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add(ClaimsHeaderAuthentication.Header, subject?.ToString() ?? string.Empty);
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return new Answer(response.StatusCode, CodeOf(text));
    }

    public async ValueTask DisposeAsync() => await app.DisposeAsync();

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

    private static string? CodeOf(string text)
    {
        if (text.Length == 0) return null;

        using var problem = JsonDocument.Parse(text);
        return problem.RootElement.TryGetProperty("code", out var code) ? code.GetString() : null;
    }

    /// <summary>What a caller sees: the status and the code of the problem details, where the answer has any.</summary>
    public sealed record Answer(
        HttpStatusCode Status,
        string? Code);
}

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server, mapped, authorized and answering errors as its service host does, with
/// the real handlers. Compliance knows no pharmacy, and the model answers every question with one word. It answers what
/// a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class AssistantHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private readonly FakeChatClient model;

    private AssistantHost(
        WebApplication app,
        FakeChatClient model)
    {
        this.app = app;
        this.model = model;
    }

    public static async Task<AssistantHost> StartAsync(CancellationToken cancellationToken)
    {
        var model = new FakeChatClient("Gern.");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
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
            .AddSingleton<IChatClient>(model)
            .AddSingleton(TimeProvider.System);
        new AssistantModule().AddServices(builder.Services, configuration);
        var assignments = Substitute.For<IMyAssignments>();
        assignments.ListOpenCoursesAsync(default!, default!, default!, cancellationToken)
            .ReturnsForAnyArgs(new Result<PagedResult<AssistantOpenCourseDto>>(AssistantFailures.ModuleNotFound()));
        var compliance = Substitute.For<ITeamCompliance>();
        compliance.ListOverdueCoursesAsync(default!, default!, default!, cancellationToken)
            .ReturnsForAnyArgs(new Result<AssistantTeamOverdueDto>(AssistantFailures.ModuleNotFound()));
        var members = Substitute.For<IPharmacyMembers>();
        members.ListMembersAsync(default!, default!, default!, cancellationToken)
            .ReturnsForAnyArgs(new Result<PagedResult<PharmacyMember>>(AssistantFailures.ModuleNotFound()));
        builder.Services
            .AddSingleton(assignments)
            .AddSingleton(compliance)
            .AddSingleton(members)
            .AddSingleton(Substitute.For<ICourseContent>());
        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseBadRequestResponses();
        app.UseAuthentication();
        app.UseAuthorization();
        new AssistantModule().MapEndpoints(app);
        await app.StartAsync(cancellationToken);
        return new AssistantHost(app, model);
    }

    /// <summary>Sends the request as a signed-in person.</summary>
    public async Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add(ClaimsHeaderAuthentication.Header, Guid.CreateVersion7().ToString());
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return new Answer(response.StatusCode, CodeOf(text));
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
        model.Dispose();
    }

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

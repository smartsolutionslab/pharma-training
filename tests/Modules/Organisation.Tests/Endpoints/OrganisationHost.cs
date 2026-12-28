using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server, mapped, authorized and answering errors as its service host does, with
/// the real handlers over an in-memory store. It answers what a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class OrganisationHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private OrganisationHost(WebApplication app) => this.app = app;

    public static async Task<OrganisationHost> StartAsync(CancellationToken cancellationToken)
    {
        var store = new InMemoryPharmacyStore();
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
            .AddOrganisationApplication()
            .AddOrganisationApi()
            .AddUserRateLimit(OrganisationLimits.AcceptFrom(new ConfigurationBuilder().Build()))
            .AddSingleton(TimeProvider.System)
            .AddSingleton(InvitationMailLimits.Default)
            .AddSingleton(RecipientAndSenderMailLimits.Default)
            .AddSingleton(ErasureAlertSettings.Default)
            .AddSingleton<IDatabaseClock>(new FakeDatabaseClock(TimeProvider.System))
            .AddSingleton<IPharmacyStore>(store)
            .AddSingleton<IErasureStore>(store)
            .AddSingleton<IInvitationRecipientStore>(store)
            .AddSingleton<IInvitationSenderStore>(store)
            .AddSingleton<IOrganisationUnitOfWork>(store)
            .AddSingleton(Substitute.For<IAccounts>());
        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseBadRequestResponses();
        app.UseAuthentication();
        app.UseAuthorization();
        new OrganisationModule().MapEndpoints(app);
        await app.StartAsync(cancellationToken);
        return new OrganisationHost(app);
    }

    /// <summary>
    /// Sends the request as the person, or as a token naming none where <paramref name="subject"/> is null, holding the
    /// realm role where one is given.
    /// </summary>
    public async Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        Guid? subject,
        string? role,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Add(ClaimsHeaderAuthentication.Header, subject?.ToString() ?? string.Empty);
        if (role is not null)
        {
            request.Headers.Add(ClaimsHeaderAuthentication.RoleHeader, role);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, cancellationToken);
        var text = await response.Content.ReadAsStringAsync(cancellationToken);
        return new Answer(response.StatusCode, CodeOf(text));
    }

    public async ValueTask DisposeAsync() => await app.DisposeAsync();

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

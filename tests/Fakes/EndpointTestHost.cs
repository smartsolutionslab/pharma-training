using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.Tests.Fakes;

/// <summary>
/// A module's endpoints on a loopback server, mapped, authorized and answering errors as its service host does, signing
/// each request in through <see cref="ClaimsHeaderAuthentication"/>. A module's tests derive their host from it, giving
/// the module's services and endpoints; it answers what a caller sees of a request.
/// </summary>
public abstract class EndpointTestHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private readonly string displayName;

    protected EndpointTestHost(
        WebApplication app,
        string displayName)
    {
        this.app = app;
        this.displayName = displayName;
    }

    public virtual async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    /// <summary>Builds and starts the application: the module's services as <paramref name="addServices"/> adds them, its endpoints as <paramref name="mapEndpoints"/> maps them.</summary>
    protected static async Task<WebApplication> StartApplicationAsync(
        Action<IServiceCollection> addServices,
        Action<IEndpointRouteBuilder> mapEndpoints,
        CancellationToken cancellationToken)
    {
        Ensure.That(addServices).IsNotNull();
        Ensure.That(mapEndpoints).IsNotNull();

        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services
            .AddAuthentication(ClaimsHeaderAuthentication.Name)
            .AddScheme<AuthenticationSchemeOptions, ClaimsHeaderAuthentication>(ClaimsHeaderAuthentication.Name, null);
        builder.Services.AddAuthorization().AddPersonRequirement();
        builder.Services
            .AddErrorResponses()
            .AddDispatcher();
        addServices(builder.Services);
        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseBadRequestResponses();
        app.UseAuthentication();
        app.UseAuthorization();
        mapEndpoints(app);
        await app.StartAsync(cancellationToken);
        return app;
    }

    /// <summary>
    /// Sends the request as the person, or as a token naming none where <paramref name="subject"/> is null, holding the
    /// realm role where one is given.
    /// </summary>
    protected async Task<Answer> AnswerAsync(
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
        request.Headers.Add(ClaimsHeaderAuthentication.NameHeader, displayName);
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

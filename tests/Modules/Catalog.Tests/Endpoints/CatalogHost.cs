using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server, mapped, authorized and answering errors as its service host does, with
/// the real handlers over an in-memory store. It answers what a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class CatalogHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private CatalogHost(WebApplication app) => this.app = app;

    public static async Task<CatalogHost> StartAsync(CancellationToken cancellationToken)
    {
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
            .AddCatalogApplication()
            .AddCatalogApi()
            .AddSingleton<ICourseVersionStore>(new InMemoryCourseVersionStore())
            .AddSingleton(Substitute.For<IBlobUrls>());
        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseBadRequestResponses();
        app.UseAuthentication();
        app.UseAuthorization();
        new CatalogModule().MapEndpoints(app);
        await app.StartAsync(cancellationToken);
        return new CatalogHost(app);
    }

    /// <summary>Gets the path as the person, or as a token naming none where <paramref name="subject"/> is null.</summary>
    public async Task<Answer> GetAsync(
        string path,
        Guid? subject,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
        client.DefaultRequestHeaders.Add(ClaimsHeaderAuthentication.Header, subject?.ToString() ?? string.Empty);
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), cancellationToken);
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

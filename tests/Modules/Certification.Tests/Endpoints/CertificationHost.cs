using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Exports;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server, mapped, authorized and answering errors as its service host does, with
/// the real handlers over in-memory stores. It answers what a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class CertificationHost : IAsyncDisposable
{
    private readonly WebApplication app;

    private CertificationHost(WebApplication app) => this.app = app;

    public static async Task<CertificationHost> StartAsync(CancellationToken cancellationToken)
    {
        var memberships = new InMemoryMembershipStore();
        var limits = CertificationVerificationLimits.From(new ConfigurationBuilder().Build());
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
            .AddCertificationApplication()
            .AddCertificationApi()
            .AddUserRateLimit(limits)
            .AddSingleton(TimeProvider.System)
            .AddSingleton<IMembershipStore>(memberships)
            .AddSingleton<ICertificateStore>(new InMemoryCertificateStore(memberships))
            .AddSingleton<IPharmacyRetentionStore>(new InMemoryPharmacyRetentionStore())
            .AddSingleton<IBlobReads>(new InMemoryBlobReads())
            .AddSingleton(Substitute.For<IBlobUrls>());
        var app = builder.Build();
        app.UseExceptionHandler();
        app.UseBadRequestResponses();
        app.UseAuthentication();
        app.UseAuthorization();
        new CertificationModule().MapEndpoints(app);
        await app.StartAsync(cancellationToken);
        return new CertificationHost(app);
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

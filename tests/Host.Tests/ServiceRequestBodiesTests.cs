using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace SmartSolutionsLab.PharmaTraining.Host.Tests;

/// <summary>
/// A service host reads at most 1 MiB of a request's body on a route without a cap of its own (#750), through Kestrel
/// as it runs: this test assembly carries a module's name as a service host's does (ModuleName <c>sample</c>), so the
/// hosting startup in src/Host applies to the hosts it builds. A route's own cap still decides, above or below it, and
/// a limit in the configuration wins.
/// </summary>
public sealed class ServiceRequestBodiesTests
{
    private const int Limit = 1_048_576;

    [Fact]
    public async Task A_body_over_one_mebibyte_on_a_route_without_a_cap_of_its_own_is_refused_with_413()
    {
        await using var app = await StartAsync();

        using var response = await PostAsync(app, "/plain", Limit + 1);

        response.StatusCode.ShouldBe(HttpStatusCode.RequestEntityTooLarge);
    }

    [Fact]
    public async Task A_body_of_one_mebibyte_is_read_by_a_route_without_a_cap_of_its_own()
    {
        await using var app = await StartAsync();

        using var response = await PostAsync(app, "/plain", Limit);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var read = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        read.ShouldBe(Limit.ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_route_that_raises_its_own_cap_reads_more()
    {
        await using var app = await StartAsync();

        using var response = await PostAsync(app, "/raised", Limit + 1);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_limit_in_the_configuration_wins()
    {
        var settings = new Dictionary<string, string?>
        {
            ["Kestrel:Limits:MaxRequestBodySize"] = "2048",
        };
        await using var app = await StartAsync(settings);

        var kestrel = app.Services.GetRequiredService<IOptions<KestrelServerOptions>>().Value;
        kestrel.Limits.MaxRequestBodySize.ShouldBe(2048);
    }

    /// <summary>
    /// A host built as a service host's <c>Program.cs</c> builds one, with <c>WebApplication.CreateBuilder</c>, which
    /// runs the assembly's hosting startups (the slim builder does not), on a free port, with a route of each kind that
    /// counts what it read.
    /// </summary>
    private static async Task<WebApplication> StartAsync(IReadOnlyDictionary<string, string?>? settings = null)
    {
        var webApplicationOptions = new WebApplicationOptions
        {
            ApplicationName = typeof(ServiceRequestBodiesTests).Assembly.GetName().Name,
        };
        var builder = WebApplication.CreateBuilder(webApplicationOptions);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Configuration.AddInMemoryCollection(settings ?? new Dictionary<string, string?>());
        var app = builder.Build();
        app.MapPost("/plain", CountAsync).AllowAnonymous();
        app.MapPost("/raised", CountAsync)
            .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(2 * Limit))
            .AllowAnonymous();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }

    private static async Task<string> CountAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var read = 0L;
        var buffer = new byte[81_920];
        int count;
        while ((count = await request.Body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            read += count;
        }

        return read.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A body of that many bytes, sent with its length, as the edge forwards one.</summary>
    private static async Task<HttpResponseMessage> PostAsync(
        WebApplication app,
        string path,
        int bytes)
    {
        var addresses = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>();
        var address = addresses.ShouldNotBeNull().Addresses.First();
        using var client = new HttpClient { BaseAddress = new Uri(address) };
        // Behind 100-continue, as the edge forwards a body (ADR 0021): a refusal comes before the body is sent.
        client.DefaultRequestHeaders.ExpectContinue = true;
        using var content = new ByteArrayContent(Encoding.ASCII.GetBytes(new string('a', bytes)));
        return await client.PostAsync(new Uri(path, UriKind.Relative), content, TestContext.Current.CancellationToken);
    }
}

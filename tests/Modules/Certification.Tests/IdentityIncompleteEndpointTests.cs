using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Api.Endpoints;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Commands.SetRetentionPeriod;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests;

/// <summary>
/// A token that names no person is answered 403 <c>certification.identity-incomplete</c> by every endpoint that acts
/// for the caller, and nothing the caller may see is read. The endpoints are mapped as the module maps them, with the
/// real dispatcher; the request delegate is invoked directly, with authorization already passed. Only the handler of
/// the retention period's change is registered, since its endpoint passes the absent caller on to it; any other request
/// sent would find no handler and fail the test.
/// </summary>
public sealed class IdentityIncompleteEndpointTests : IAsyncDisposable
{
    private const string RetentionPeriod = "/pharmacies/{id:guid}/retention-period";
    private const string Export = "/pharmacies/{id:guid}/certificates/export";
    private const string Document = "/certificates/{id:guid}/pdf";
    private const string MyCertificates = "/me/certificates";

    private readonly IMembershipStore memberships = Substitute.For<IMembershipStore>();
    private readonly IPharmacyRetentionStore retention = Substitute.For<IPharmacyRetentionStore>();
    private readonly WebApplication app;

    public IdentityIncompleteEndpointTests()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddDispatcher();
        builder.Services
            .AddSingleton(memberships)
            .AddSingleton(retention)
            .AddScoped<ICommandHandler<SetRetentionPeriod, Result<Unit>>, SetRetentionPeriodHandler>();
        app = builder.Build();
        new RetentionPeriodEndpoints().Map(app);
        new CertificateExportEndpoint().Map(app);
        new CertificateDocumentEndpoints().Map(app);
        new MyCertificatesEndpoints().Map(app);
    }

    [Theory]
    [InlineData(RetentionPeriod)]
    [InlineData(Export)]
    [InlineData(Document)]
    [InlineData(MyCertificates)]
    public async Task A_read_for_a_token_without_a_person_is_refused_as_identity_incomplete(string route)
    {
        var answer = await SendAsync(HttpMethods.Get, route, body: null);

        answer.ShouldBe(IdentityIncomplete());
        memberships.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_change_of_the_retention_period_for_a_token_without_a_person_is_refused_as_identity_incomplete()
    {
        var answer = await SendAsync(HttpMethods.Put, RetentionPeriod, """{"years":5}""");

        answer.ShouldBe(IdentityIncomplete());
        memberships.ReceivedCalls().ShouldBeEmpty();
        retention.ReceivedCalls().ShouldBeEmpty();
    }

    public async ValueTask DisposeAsync() => await app.DisposeAsync();

    private static Answer IdentityIncomplete()
    {
        var error = CertificateFailures.IdentityIncomplete();
        error.Code.ShouldBe("certification.identity-incomplete");
        return new Answer(HttpStatusCode.Forbidden, error.Code, error.Message);
    }

    private async Task<Answer> SendAsync(
        string method,
        string route,
        string? body)
    {
        var endpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(candidate => candidate.RoutePattern.RawText == route
                && (candidate.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) ?? false));
        await using var scope = app.Services.CreateAsyncScope();
        using var response = new MemoryStream();
        IEnumerable<Claim> claims = [new Claim("name", "Emma Editor")];
        var context = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Bearer")),
        };
        context.Request.Method = method;
        context.Request.RouteValues["id"] = Guid.CreateVersion7().ToString();
        if (body is not null)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            context.Request.ContentType = "application/json";
            context.Request.Body = new MemoryStream(bytes);
            context.Request.ContentLength = bytes.Length;
            context.Features.Set<IHttpRequestBodyDetectionFeature>(new WithBody());
        }

        context.Response.Body = response;

        await endpoint.RequestDelegate.ShouldNotBeNull()(context);

        using var problem = JsonDocument.Parse(response.ToArray());
        return new Answer(
            (HttpStatusCode)context.Response.StatusCode,
            problem.RootElement.GetProperty("code").GetString(),
            problem.RootElement.GetProperty("title").GetString());
    }

    private sealed record Answer(
        HttpStatusCode Status,
        string? Code,
        string? Title);

    /// <summary>Tells the request delegate the request has a body, as a server does for a PUT that sends one.</summary>
    private sealed class WithBody : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => true;
    }
}

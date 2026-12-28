using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Http.Tests;

/// <summary>Endpoints that refuse the way a module's do: through a Result and its <c>To*HttpResult</c>.</summary>
public sealed class RetryLaterEndpoints : IEndpoint
{
    /// <summary>
    /// How far after the host's now the refusals of <c>/later</c>, <c>/later-create</c> and <c>/later-change</c> may be
    /// retried.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(90.2);

    /// <summary>How far the clock that refused <c>/later-ahead</c> is ahead of the host's (#294).</summary>
    public static readonly TimeSpan Ahead = TimeSpan.FromDays(3);

    /// <summary>How far the clock that refused <c>/later-behind</c> is behind the host's (#294).</summary>
    public static readonly TimeSpan Behind = TimeSpan.FromHours(1);

    /// <summary>What <c>/union</c> answers when nothing refuses it.</summary>
    public const string Value = "answer";

    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapGet("/later", (TimeProvider time) =>
        {
            Result<string> refused = ApiError.RetryLater(
                new TooSoon(),
                time.GetUtcNow() + Wait);
            return refused.ToHttpResult();
        });

        // Refused on another clock than the host's, as the database's: the refusal carries the instant it was refused at.
        endpoints.MapGet("/later-ahead", (TimeProvider time) =>
        {
            var refusedAt = time.GetUtcNow() + Ahead;
            Result<string> refused = ApiError.RetryLater(
                new TooSoon(),
                refusedAt + Wait,
                refusedAt);
            return refused.ToHttpResult();
        });

        endpoints.MapGet("/later-behind", (TimeProvider time) =>
        {
            var refusedAt = time.GetUtcNow() - Behind;
            Result<string> refused = ApiError.RetryLater(
                new TooSoon(),
                refusedAt + Wait,
                refusedAt);
            return refused.ToHttpResult();
        });

        endpoints.MapGet("/past", (TimeProvider time) =>
        {
            Result<string> refused = ApiError.RetryLater(
                new TooSoon(),
                time.GetUtcNow() - TimeSpan.FromSeconds(5));
            return refused.ToHttpResult();
        });

        endpoints.MapPost("/later-create", (TimeProvider time) =>
        {
            Result<string> refused = ApiError.RetryLater(
                new TooSoon(),
                time.GetUtcNow() + Wait);
            return refused.ToCreatedHttpResult(value => $"/refusals/{value}");
        });

        endpoints.MapPut("/later-change", (TimeProvider time) =>
        {
            Result<Unit> refused = ApiError.RetryLater(
                new TooSoon(),
                time.GetUtcNow() + Wait);
            return refused.ToNoContentHttpResult();
        });

        endpoints.MapGet("/conflict", () =>
        {
            Result<string> refused = ApiError.From(new TooSoon(), HttpStatusCode.Conflict);
            return refused.ToHttpResult();
        });

        MapUnionResults(endpoints);
    }

    /// <summary>The same answers from the union results a moved module returns, each as a value and as a refusal.</summary>
    private static void MapUnionResults(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/union", () =>
        {
            Result<string> found = Value;
            return found.ToHttpResult();
        });
        endpoints.MapPost("/union", () =>
        {
            Result<string> created = Value;
            return created.ToCreatedHttpResult(value => $"/refusals/{value}");
        });
        endpoints.MapPut("/union", () =>
        {
            Result<Unit> changed = Unit.Value;
            return changed.ToNoContentHttpResult();
        });
        endpoints.MapPost("/union-idempotent", (bool created) =>
        {
            Result<string> requested = Value;
            return requested.ToCreatedOrOkHttpResult(created, value => $"/refusals/{value}");
        });

        endpoints.MapPost("/union-idempotent-later", (bool created, TimeProvider time) =>
        {
            Result<string> refused = Later(time);
            return refused.ToCreatedOrOkHttpResult(created, value => $"/refusals/{value}");
        });
        endpoints.MapGet("/union-later", (TimeProvider time) =>
        {
            Result<string> refused = Later(time);
            return refused.ToHttpResult();
        });
        endpoints.MapPost("/union-later", (TimeProvider time) =>
        {
            Result<string> refused = Later(time);
            return refused.ToCreatedHttpResult(value => $"/refusals/{value}");
        });
        endpoints.MapPut("/union-later", (TimeProvider time) =>
        {
            Result<Unit> refused = Later(time);
            return refused.ToNoContentHttpResult();
        });
    }

    private static ApiError Later(TimeProvider time)
    {
        var refusedAt = time.GetUtcNow();
        return ApiError.RetryLater(
            new TooSoon(),
            refusedAt + Wait,
            refusedAt);
    }

    /// <summary>A refusal for now, not for good.</summary>
    public sealed record TooSoon() : DomainError("refusals.too-soon", "Asked a moment ago; ask again later.");
}

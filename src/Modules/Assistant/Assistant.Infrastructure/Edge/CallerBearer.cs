using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>
/// The bearer token of the HTTP request the agent runs in, if there is one (#616 D10): none outside a request (a
/// consumer, a background job), without an <c>Authorization</c> header, with another scheme or with an empty token.
/// </summary>
internal static class CallerBearer
{
    private const string Scheme = "Bearer ";

    public static Option<string> Of(IHttpContextAccessor accessor)
    {
        var headers = accessor.HttpContext?.Request.Headers.Authorization;
        if (headers is not { Count: 1 } values) return Option<string>.None;

        var authorization = values[0];
        if (authorization is null || !authorization.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return Option<string>.None;
        }

        var token = authorization[Scheme.Length..].Trim();
        if (token.Length == 0) return Option<string>.None;

        return Option<string>.Some(token);
    }
}

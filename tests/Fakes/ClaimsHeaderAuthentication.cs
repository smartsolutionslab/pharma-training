using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SmartSolutionsLab.PharmaTraining.Tests.Fakes;

/// <summary>
/// Signs a request in with the subject its <c>X-Test-Subject</c> header names, or without one where the header is blank,
/// under the name its <c>X-Test-Name</c> header gives and holding the realm role its <c>X-Test-Role</c> header names.
/// </summary>
public sealed class ClaimsHeaderAuthentication(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Name = "test";

    public const string Header = "X-Test-Subject";

    /// <summary>The token's <c>name</c>, where the request gives one.</summary>
    public const string NameHeader = "X-Test-Name";

    /// <summary>The realm role the token holds, where the request names one.</summary>
    public const string RoleHeader = "X-Test-Role";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(Header, out var header)) return Task.FromResult(AuthenticateResult.NoResult());

        var identity = new ClaimsIdentity(Name);
        if (Request.Headers.TryGetValue(NameHeader, out var name))
        {
            identity.AddClaim(new Claim("name", name.ToString()));
        }

        var subject = header.ToString();
        if (subject.Length > 0)
        {
            identity.AddClaim(new Claim("sub", subject));
        }

        if (Request.Headers.TryGetValue(RoleHeader, out var role))
        {
            identity.AddClaim(new Claim(identity.RoleClaimType, role.ToString()));
        }

        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}

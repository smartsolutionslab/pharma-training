namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Keeps cookies by name and sends them back, as a browser does on localhost, and stops at every redirect. Keycloak marks
/// its session cookies Secure; a browser treats http://localhost as secure and sends them, .NET's CookieContainer does not
/// over http.
/// </summary>
internal sealed class LocalhostCookies() : DelegatingHandler(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
{
    private readonly Dictionary<string, string> cookies = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (cookies.Count > 0)
        {
            request.Headers.Add("Cookie", string.Join("; ", cookies.Select(cookie => $"{cookie.Key}={cookie.Value}")));
        }

        var response = await base.SendAsync(request, cancellationToken);
        if (response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            foreach (var value in values)
            {
                Keep(value);
            }
        }

        return response;
    }

    private void Keep(string setCookie)
    {
        var pair = setCookie.Split(';', 2)[0];
        var at = pair.IndexOf('=', StringComparison.Ordinal);
        if (at <= 0)
        {
            return;
        }

        var name = pair[..at].Trim();
        var content = pair[(at + 1)..];
        if (content.Length == 0 || setCookie.Contains("Max-Age=0", StringComparison.OrdinalIgnoreCase))
        {
            cookies.Remove(name);
            return;
        }

        cookies[name] = content;
    }
}

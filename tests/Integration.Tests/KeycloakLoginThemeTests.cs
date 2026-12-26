using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #502: the realm <c>pharma-training</c>'s pages wear the login theme <c>pharma-training</c>, and everything it loads
/// reaches the browser through the published <c>auth</c> proxy, with production's routes, in front of run mode's Keycloak
/// (<see cref="PublishedAuthProxy"/>). The master realm keeps Keycloak's own theme. Run mode's Keycloak writes its own
/// address into every link and form action; a browser behind the proxy would see the proxy's, so each is sent to the
/// proxy by its path and query.
/// </summary>
[Trait("Scope", "Platform")]
public partial class KeycloakLoginThemeTests(AspireFixture aspire)
{
    private const string Theme = "pharma-training";

    private const string ThemePath = $"/login/{Theme}/";

    private const string WebClient = "pharma-training-web";

    private const string WebApp = "http://localhost:5173/";

    /// <summary>The web client requires PKCE (S256); the code is never exchanged, so RFC 7636's example challenge will do.</summary>
    private const string PkceChallenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    private readonly KeycloakAdmin keycloak = new(aspire);

    [Fact]
    public async Task The_login_page_loads_the_theme_through_the_auth_proxy()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var proxy = await PublishedAuthProxy.StartAsync(
            aspire,
            PublishedAppHost.Production,
            cancellationToken);
        using var client = PublishedAuthProxy.Client();

        using var response = await client.GetAsync(
            Through(proxy, SignIn(KeycloakAdmin.Realm, WebClient, WebApp)),
            cancellationToken);
        var page = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, page);

        var stylesheets = Stylesheets().Matches(page).Select(match => Address(match.Groups["href"].Value)).ToList();
        var themeStylesheet = stylesheets.SingleOrDefault(address => address.AbsolutePath.EndsWith(
            $"{ThemePath}css/pharma-training.css",
            StringComparison.Ordinal));
        themeStylesheet.ShouldNotBeNull($"The login page links no stylesheet ending {ThemePath}css/pharma-training.css. It links: {string.Join(", ", stylesheets)}");
        var icon = Icon().Match(page);
        icon.Success.ShouldBeTrue("The login page links no favicon.");
        var favicon = Address(icon.Groups["href"].Value);
        favicon.AbsolutePath.ShouldEndWith(
            $"{ThemePath}img/favicon.ico",
            Case.Sensitive,
            "The login page's favicon is not the theme's.");
        var header = Header().Match(page);
        header.Success.ShouldBeTrue("The login page has no #kc-header-wrapper.");
        WebUtility.HtmlDecode(Regex.Replace(
            header.Groups["content"].Value,
            "<[^>]*>",
            string.Empty,
            RegexOptions.None,
            TimeSpan.FromSeconds(1))).Trim()
            .ShouldBe("Pharma Training", "The login header should show the app's name (the realm's displayNameHtml).");

        List<string> unreachable = [];
        foreach (var address in stylesheets.Append(favicon))
        {
            using var resource = await client.GetAsync(Through(proxy, address), cancellationToken);
            if (resource.StatusCode != HttpStatusCode.OK)
            {
                unreachable.Add($"{address.PathAndQuery} answered {(int)resource.StatusCode} through the proxy");
            }
        }

        using var css = await client.GetAsync(Through(proxy, themeStylesheet), cancellationToken);
        var stylesheet = await css.Content.ReadAsStringAsync(cancellationToken);
        var loaded = CssUrl().Matches(stylesheet).Select(match => new Uri(
            themeStylesheet,
            match.Groups["url"].Value)).Distinct().ToList();
        loaded.ShouldNotBeEmpty("The theme's stylesheet loads no fonts and no logo.");
        List<string> different = [];
        foreach (var address in loaded)
        {
            using var resource = await client.GetAsync(Through(proxy, address), cancellationToken);
            if (resource.StatusCode != HttpStatusCode.OK)
            {
                unreachable.Add($"{address.PathAndQuery} answered {(int)resource.StatusCode} through the proxy");
                continue;
            }

            var served = await resource.Content.ReadAsByteArrayAsync(cancellationToken);
            var file = ThemeFile(address);
            if (!File.Exists(file) || !served.AsSpan().SequenceEqual(File.ReadAllBytes(file)))
            {
                different.Add($"{address.AbsolutePath} is not the theme's {file}");
            }
        }

        unreachable.ShouldBeEmpty("Everything the login page and the theme's stylesheet load should answer 200 through the auth proxy.");
        different.ShouldBeEmpty("The theme's fonts and logo should come back as the files in the repository.");
    }

    /// <summary>The master realm is Keycloak's administration; it keeps Keycloak's own look. The proxy forwards no master realm.</summary>
    [Fact]
    public async Task The_master_realms_login_page_keeps_keycloaks_own_theme()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var identity = keycloak.Identity();
        var console = $"{$"{identity.BaseAddress}".TrimEnd('/')}/admin/master/console/";

        using var response = await identity.GetAsync(
            SignIn("master", "security-admin-console", console),
            cancellationToken);
        var page = await response.Content.ReadAsStringAsync(cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, page);
        page.ShouldContain(
            "/login/keycloak.v2/",
            Case.Sensitive,
            "The master realm's login page does not use Keycloak's own keycloak.v2; this test proves nothing.");
        page.ShouldNotContain(
            ThemePath,
            Case.Sensitive,
            "The master realm's login page wears the project's login theme; it should keep Keycloak's own.");
    }

    /// <summary>
    /// The pages a user reaches after signing in with an action pending, as an invited person does: setting a new password
    /// and verifying the address. Each wears the theme. (<c>VERIFY_EMAIL</c> sends a mail to Mailpit; nothing reads it.)
    /// </summary>
    [Theory]
    [InlineData("UPDATE_PASSWORD", "login-login-update-password")]
    [InlineData("VERIFY_EMAIL", "login-login-verify-email")]
    public async Task The_update_password_and_verify_email_pages_use_the_theme(
        string action,
        string pageId)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var email = $"theme-{Guid.CreateVersion7():N}@example.com";
        var password = $"Theme-{Guid.CreateVersion7():N}";
        var user = await keycloak.CreateUserAsync(email, emailVerified: action != "VERIFY_EMAIL", cancellationToken);
        try
        {
            await keycloak.SetPasswordAsync(user, password, cancellationToken);
            await keycloak.RequireActionsAsync(user, [action], cancellationToken);
            await using var proxy = await PublishedAuthProxy.StartAsync(
                aspire,
                PublishedAppHost.Production,
                cancellationToken);
            using var browser = new HttpClient(new LocalhostCookies());

            using var form = await browser.GetAsync(
                Through(proxy, SignIn(KeycloakAdmin.Realm, WebClient, WebApp)),
                cancellationToken);
            var signIn = await form.Content.ReadAsStringAsync(cancellationToken);
            form.StatusCode.ShouldBe(HttpStatusCode.OK, signIn);
            var formAction = LoginFormAction().Match(signIn);
            formAction.Success.ShouldBeTrue($"no sign-in form in: {signIn}");
            using var fields = new FormUrlEncodedContent(new Dictionary<string, string> { ["username"] = email, ["password"] = password, ["credentialId"] = string.Empty });
            // Each answer is disposed on every path: the redirect it gives way to, a failed request or a failed assertion.
            var answer = await browser.PostAsync(
                Through(proxy, Address(formAction.Groups["action"].Value)),
                fields,
                cancellationToken);
            string page;
            try
            {
                for (var hops = 0; hops < 10 && answer.Headers.Location is { } location && !location.ToString().StartsWith(
                    WebApp,
                    StringComparison.Ordinal); hops++)
                {
                    var next = Through(proxy, Address(location.ToString()));
                    answer.Dispose();
                    answer = await browser.GetAsync(next, cancellationToken);
                }

                page = await answer.Content.ReadAsStringAsync(cancellationToken);
                answer.StatusCode.ShouldBe(HttpStatusCode.OK, page);
            }
            finally
            {
                answer.Dispose();
            }

            page.ShouldContain(
                $"data-page-id=\"{pageId}\"",
                Case.Sensitive,
                $"After signing in with {action} pending, Keycloak did not show the page {pageId}: {page}");
            Stylesheets().Matches(page).Select(match => Address(match.Groups["href"].Value).AbsolutePath)
                .ShouldContain(
                    path => path.EndsWith($"{ThemePath}css/pharma-training.css", StringComparison.Ordinal),
                    $"The page {pageId} does not link the theme's stylesheet.");
        }
        finally
        {
            await keycloak.DeleteUserAsync(user, cancellationToken);
        }
    }

    /// <summary>The realm's authorization endpoint, as a browser opens it to sign in to the client.</summary>
    private static Uri SignIn(
        string realm,
        string client,
        string redirect) =>
        new(
            $"/realms/{realm}/protocol/openid-connect/auth?client_id={client}&redirect_uri={Uri.EscapeDataString(redirect)}&response_type=code&scope=openid&code_challenge={PkceChallenge}&code_challenge_method=S256",
            UriKind.Relative);

    /// <summary>An address of a page, HTML-decoded; a path alone is read against a placeholder host.</summary>
    private static Uri Address(string href)
    {
        var decoded = WebUtility.HtmlDecode(href);
        return Uri.TryCreate(
            decoded,
            UriKind.Absolute,
            out var absolute) && absolute.Scheme.StartsWith("http", StringComparison.Ordinal)
            ? absolute
            : new Uri(new Uri("http://keycloak.invalid/"), decoded);
    }

    /// <summary>The same path and query, on the proxy.</summary>
    private static Uri Through(
        WebApplication proxy,
        Uri address) =>
        PublishedAuthProxy.Raw(proxy, address.IsAbsoluteUri ? address.PathAndQuery : $"{address}");

    /// <summary>The file in the theme's resources that a URL under <c>/login/pharma-training/</c> serves.</summary>
    private static string ThemeFile(Uri address)
    {
        var path = address.AbsolutePath;
        var at = path.IndexOf(ThemePath, StringComparison.Ordinal);
        var relative = at < 0 ? path.TrimStart('/') : path[(at + ThemePath.Length)..];
        return Path.Combine(
            RepositoryRoot(),
            "src",
            "AppHost",
            "keycloak",
            "themes",
            Theme,
            "login",
            "resources",
            relative.Replace('/', Path.DirectorySeparatorChar));
    }

    /// <summary>The project root: the directory above the test output that holds build.proj.</summary>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "build.proj")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("build.proj not found above the test output directory.");
    }

    [GeneratedRegex("<link(?=[^>]*rel=\"stylesheet\")[^>]*href=\"(?<href>[^\"]+)\"")]
    private static partial Regex Stylesheets();

    [GeneratedRegex("<link(?=[^>]*rel=\"(?:shortcut )?icon\")[^>]*href=\"(?<href>[^\"]+)\"")]
    private static partial Regex Icon();

    [GeneratedRegex("id=\"kc-header-wrapper\"[^>]*>(?<content>.*?)</div>", RegexOptions.Singleline)]
    private static partial Regex Header();

    [GeneratedRegex("<form(?=[^>]*id=\"kc-form-login\")[^>]*action=\"(?<action>[^\"]+)\"")]
    private static partial Regex LoginFormAction();

    [GeneratedRegex(@"url\(\s*['""]?(?<url>[^'"")\s]+)")]
    private static partial Regex CssUrl();
}

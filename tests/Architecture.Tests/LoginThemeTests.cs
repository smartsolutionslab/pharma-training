using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// #502: the realm <c>pharma-training</c>'s Keycloak pages wear a login theme of the project's own,
/// <c>src/AppHost/keycloak/themes/pharma-training/login</c>, which extends Keycloak's <c>keycloak.v2</c>. Both realm files
/// name it and show the app's name in the login header alone (<c>displayNameHtml</c>; <c>displayName</c> would change the
/// page titles and the emails too). Read as plain files; the browser's view is <c>web/app/e2e/login-theme.spec.ts</c>.
/// </summary>
public partial class LoginThemeTests
{
    private const string Theme = "pharma-training";

    private const string ThemeDirectory = "src/AppHost/keycloak/themes/pharma-training/login";

    [Theory]
    [InlineData("src/AppHost/keycloak/realm.json")]
    [InlineData("src/AppHost/realms/realm.json")]
    public void Both_realms_use_the_pharma_training_login_theme(string realm)
    {
        var loginTheme = Read(realm)["loginTheme"]?.GetValue<string>();

        loginTheme.ShouldBe(Theme, $"{realm} should name the login theme \"{Theme}\" in \"loginTheme\".");
    }

    [Theory]
    [InlineData("src/AppHost/keycloak/realm.json")]
    [InlineData("src/AppHost/realms/realm.json")]
    public void Both_realms_show_the_apps_name_in_the_login_header_alone(string realm)
    {
        var json = Read(realm).AsObject();

        var header = json["displayNameHtml"]?.GetValue<string>();

        header.ShouldBe(
            "Pharma Training",
            $"{realm} should show \"Pharma Training\" in the login header (\"displayNameHtml\").");
        json.ContainsKey("displayName").ShouldBeFalse($"{realm} sets \"displayName\", which changes the page titles and every email; the name belongs in \"displayNameHtml\" alone.");
    }

    [Fact]
    public void The_theme_extends_keycloak_v2_and_keeps_its_stylesheet()
    {
        var path = Path.Combine(RepositoryRoot(), ThemeDirectory, "theme.properties");
        File.Exists(path).ShouldBeTrue($"{ThemeDirectory}/theme.properties does not exist.");

        var properties = File.ReadAllLines(path)
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .Select(line => line.Split('=', 2))
            .Where(pair => pair.Length == 2)
            .ToDictionary(pair => pair[0].Trim(), pair => pair[1].Trim(), StringComparer.Ordinal);

        properties.GetValueOrDefault("parent").ShouldBe(
            "keycloak.v2",
            "The login theme should extend keycloak.v2 (parent=keycloak.v2).");
        var styles = properties.GetValueOrDefault("styles", string.Empty).Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries);
        styles.FirstOrDefault().ShouldBe(
            "css/styles.css",
            "The theme's styles should start with keycloak.v2's css/styles.css: a child's styles replace its parent's.");
        styles.ShouldContain("css/pharma-training.css", "The theme's styles should load css/pharma-training.css.");
    }

    [Fact]
    public void Every_url_the_themes_stylesheet_loads_is_a_file_of_the_theme()
    {
        var resources = Path.Combine(RepositoryRoot(), ThemeDirectory, "resources");
        var stylesheet = Path.Combine(resources, "css", "pharma-training.css");
        File.Exists(stylesheet).ShouldBeTrue($"{ThemeDirectory}/resources/css/pharma-training.css does not exist.");

        var css = File.ReadAllText(stylesheet);
        var urls = Import().Matches(css).Select(match => match.Groups["url"].Value)
            .Concat(Url().Matches(css).Select(match => match.Groups["url"].Value))
            .ToList();

        List<string> problems = [];
        foreach (var url in urls)
        {
            if (Remote().IsMatch(url) || url.StartsWith('/'))
            {
                problems.Add($"{url} is not relative to the stylesheet: the theme serves its own files, from no other host.");
                continue;
            }

            var file = Path.GetFullPath(Path.Combine(
                Path.GetDirectoryName(stylesheet) ?? resources,
                url.Split('?', '#')[0]));
            if (!file.StartsWith(
                Path.GetFullPath(resources) + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) || !File.Exists(file))
            {
                problems.Add($"{url} is not a file under {ThemeDirectory}/resources.");
            }
        }

        problems.ShouldBeEmpty();
    }

    private static JsonNode Read(string relativePath)
    {
        var path = Path.Combine(RepositoryRoot(), relativePath);
        File.Exists(path).ShouldBeTrue($"{relativePath} does not exist.");
        return JsonNode.Parse(File.ReadAllText(path)) ?? throw new ShouldAssertException($"{relativePath} is empty.");
    }

    /// <summary>The project root: the directory above the test output that holds build.proj, as WorkflowActionsArePinned finds it.</summary>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "build.proj")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("build.proj not found above the test output directory.");
    }

    [GeneratedRegex(@"@import\s+(?:url\(\s*)?['""]?(?<url>[^'"")\s;]+)")]
    private static partial Regex Import();

    [GeneratedRegex(@"url\(\s*['""]?(?<url>[^'"")\s]+)")]
    private static partial Regex Url();

    /// <summary>A URL the browser would fetch from another host: https://…, //… or any other scheme with a host, or data:.</summary>
    [GeneratedRegex(@"^(?:[a-z][a-z\d+.-]*:)", RegexOptions.IgnoreCase)]
    private static partial Regex Remote();
}

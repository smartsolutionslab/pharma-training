using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder.Tests;

/// <summary>The routes of <c>web/app/openapi.json</c>, the edge's public API, as their method and a pattern of their path.</summary>
internal static class OpenApiDocument
{
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    /// <summary>Whether the document describes the method on the path (the edge's, without <c>/api</c>).</summary>
    public static bool Describes(
        string method,
        string path) =>
        Routes().Any(route => route.Method == method && Regex.IsMatch(
            path,
            route.Pattern,
            RegexOptions.None,
            MatchTimeout));

    private static List<(string Method, string Pattern)> Routes()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "build.proj")))
        {
            root = root.Parent;
        }

        var path = Path.Combine(
            root?.FullName ?? throw new InvalidOperationException("build.proj not found above the test output."),
            "web",
            "app",
            "openapi.json");
        var document = JsonNode.Parse(File.ReadAllText(path)) ?? throw new JsonException($"{path} is empty.");
        List<(string Method, string Pattern)> routes = [];
        foreach (var (template, operations) in document["paths"]?.AsObject() ?? [])
        {
            var pattern = "^" + Regex.Replace(
                Regex.Escape(template),
                @"\\\{\w+}",
                "[^/]+",
                RegexOptions.None,
                MatchTimeout) + "$";
            foreach (var (method, _) in operations?.AsObject() ?? [])
            {
                routes.Add((method.ToUpperInvariant(), pattern));
            }
        }

        return routes;
    }
}

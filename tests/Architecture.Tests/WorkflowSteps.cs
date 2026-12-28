using System.Diagnostics;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>Runs a workflow's own steps here, as the runner runs them, for the tests of what a step does.</summary>
public static partial class WorkflowSteps
{
    /// <summary>A step's env with each expression replaced by its value in <paramref name="values"/>.</summary>
    public static Dictionary<string, string> Filled(
        YamlNode step,
        Dictionary<string, string> values) =>
        Workflows.Env(step).ToDictionary(
            entry => entry.Name,
            entry => Expression().Replace(entry.Value, expression => values[expression.Groups["expression"].Value]),
            StringComparer.Ordinal);

    /// <summary>Runs a script as a step with <c>shell: bash</c> runs, without the developer's git configuration.</summary>
    public static async Task<(int ExitCode, string Output)> RunBashAsync(
        string directory,
        string script,
        Dictionary<string, string> environment)
    {
        var start = new ProcessStartInfo("bash", ["--noprofile", "--norc", "-eo", "pipefail", "-c", script])
        {
            WorkingDirectory = directory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var inherited = start.Environment.Keys.Where(key => key.StartsWith("GIT_", StringComparison.Ordinal)).ToList();
        foreach (var name in inherited)
        {
            start.Environment.Remove(name);
        }

        start.Environment["GIT_CONFIG_GLOBAL"] = "/dev/null";
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        using var process = Process.Start(start) ?? throw new InvalidOperationException("bash did not start.");
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        return (process.ExitCode, $"{await output}{await error}");
    }

    /// <summary>An expression in a step's env, <c>${{ expression }}</c>.</summary>
    [GeneratedRegex(@"\$\{\{\s*(?<expression>[^}]+?)\s*\}\}")]
    private static partial Regex Expression();
}

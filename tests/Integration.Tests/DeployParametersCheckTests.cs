using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/check-deploy-parameters.sh</c> names what a deploy lacks before it starts (#451). By hand,
/// <c>check-deploy-parameters.sh &lt;owner/repository&gt; [environment…]</c> lists each GitHub environment's secrets and
/// variables, and the repository's, with <c>gh api</c> (here a stub that answers from files as GitHub's REST API would),
/// and names every secret or variable the environment's job in <c>deploy.yml</c> reads that neither holds: run it before
/// merging a new parameter, or before the first deploy. In a deploy job, <c>check-deploy-parameters.sh --in-job</c> reads
/// the job's own <c>Parameters__*</c> instead, since the job's token may not list an environment's secrets: an empty one
/// is a secret or variable the environment lacks. It never prints a value.
/// </summary>
[Trait("Scope", "Platform")]
public partial class DeployParametersCheckTests
{
    private const string Repository = "owner/repository";

    private static readonly string Root = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        ".."));

    private static readonly string Script = Path.Combine(Root, ".github", "scripts", "check-deploy-parameters.sh");

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private static readonly string ClientSecret = new('a', 32);

    [Fact]
    public async Task In_a_job_whose_parameters_are_all_set_the_check_passes()
    {
        var run = await InJobAsync(Parameters());

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task In_a_job_an_empty_parameter_fails_naming_it_and_where_it_comes_from_never_a_value()
    {
        var parameters = Parameters();
        parameters["Parameters__smtp-from"] = string.Empty;

        var run = await InJobAsync(parameters);

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("Parameters__smtp-from is empty");
        run.Output.ShouldContain("SMTP_FROM");
        run.Output.ShouldNotContain(ClientSecret);
    }

    [Theory]
    [InlineData("Parameters__keycloak-erasure-client-secret")]
    [InlineData("Parameters__keycloak-edge-client-secret")]
    public async Task In_a_job_a_client_secret_that_is_not_32_letters_and_digits_fails_without_printing_it(string name)
    {
        var parameters = Parameters();
        const string value = "short\"quoted\\value";
        parameters[name] = value;

        var run = await InJobAsync(parameters);

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain($"{name} must be 32 or more letters and digits");
        run.Output.ShouldNotContain(value);
    }

    [Fact]
    public async Task Environments_holding_every_secret_and_variable_their_deploy_job_reads_pass()
    {
        var run = await ByHandAsync(Provided("staging"), Provided("production"));

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task A_secret_the_environment_lacks_fails_naming_the_environment_and_the_secret()
    {
        var staging = Provided("staging");
        staging.Secrets.Remove("KEYCLOAK_EDGE_CLIENT_SECRET");

        var run = await ByHandAsync(staging, Provided("production"));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("staging");
        run.Output.ShouldContain("KEYCLOAK_EDGE_CLIENT_SECRET");
        run.Output.ShouldNotContain("production:");
    }

    [Fact]
    public async Task A_variable_the_environment_lacks_fails_naming_it()
    {
        var production = Provided("production");
        production.Variables.Remove("FRONTEND_URL");

        var run = await ByHandAsync(Provided("staging"), production);

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("production");
        run.Output.ShouldContain("FRONTEND_URL");
    }

    [Fact]
    public async Task A_secret_the_repository_holds_counts_for_every_environment()
    {
        var staging = Provided("staging");
        staging.Secrets.Remove("AZURE_OPENAI_API_KEY");
        var production = Provided("production");
        production.Secrets.Remove("AZURE_OPENAI_API_KEY");

        var run = await ByHandAsync(["AZURE_OPENAI_API_KEY"], [], staging, production);

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task A_secret_found_early_in_a_long_listing_counts_as_set()
    {
        // grep -q stops reading at its first match; under pipefail the printf feeding it then fails on the broken pipe, and
        // a secret the listing holds was reported as missing. A long listing with the secrets first makes that certain.
        var staging = Provided("staging");
        var production = Provided("production");
        var others = Enumerable.Range(0, 20_000).Select(index => $"OTHER_SECRET_{index}");
        string[] held = [.. staging.Secrets.Union(production.Secrets), .. others];
        staging.Secrets.Clear();
        production.Secrets.Clear();

        var run = await ByHandAsync(held, [], staging, production);

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task An_environment_whose_secrets_cannot_be_read_fails_saying_so()
    {
        var staging = Provided("staging");
        staging.Unreadable = true;

        var run = await ByHandAsync(staging, Provided("production"));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("staging");
        run.Output.ShouldContain("could not");
    }

    [Fact]
    public async Task Named_environments_alone_are_checked()
    {
        var production = Provided("production");
        production.Secrets.Clear();

        var run = await ByHandAsync([], [], ["staging"], Provided("staging"), production);

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task An_environment_deploy_yml_does_not_deploy_fails()
    {
        var run = await ByHandAsync([], [], ["prod"], Provided("staging"), Provided("production"));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("prod");
    }

    /// <summary>Every <c>Parameters__*</c> the deploy jobs set, each with a value the check accepts.</summary>
    private static Dictionary<string, string> Parameters()
    {
        var deploy = File.ReadAllText(Path.Combine(Root, ".github", "workflows", "deploy.yml"));
        return ParameterName().Matches(deploy)
            .Select(match => match.Groups["name"].Value)
            .Distinct(StringComparer.Ordinal)
            .ToDictionary(name => name, _ => ClientSecret, StringComparer.Ordinal);
    }

    /// <summary>An environment holding every secret and variable its job in <c>deploy.yml</c> reads.</summary>
    private static ProvidedEnvironment Provided(string environment)
    {
        var job = JobText(environment);
        return new ProvidedEnvironment(
            environment,
            [.. Reference().Matches(job).Where(match => match.Groups["kind"].Value == "secrets").Select(match => match.Groups["name"].Value).Where(name => name != "GITHUB_TOKEN")],
            [.. Reference().Matches(job).Where(match => match.Groups["kind"].Value == "vars").Select(match => match.Groups["name"].Value)]);
    }

    /// <summary>The lines of the job in <c>deploy.yml</c> whose <c>environment</c> is the one named.</summary>
    private static string JobText(string environment)
    {
        var lines = File.ReadAllLines(Path.Combine(Root, ".github", "workflows", "deploy.yml"));
        List<string> job = [];
        List<string> found = [];
        var inJobs = false;
        foreach (var line in lines)
        {
            if (line.StartsWith("jobs:", StringComparison.Ordinal))
            {
                inJobs = true;
                continue;
            }

            if (!inJobs) continue;
            if (JobStart().IsMatch(line))
            {
                if (job.Any(entry => entry.Trim() == $"environment: {environment}"))
                {
                    found.AddRange(job);
                }

                job.Clear();
            }

            job.Add(line);
        }

        if (job.Any(entry => entry.Trim() == $"environment: {environment}"))
        {
            found.AddRange(job);
        }

        return string.Join('\n', found);
    }

    private static Task<CommandRun> InJobAsync(Dictionary<string, string> parameters) =>
        RunAsync(["--in-job"], parameters, _ => Task.CompletedTask);

    private static Task<CommandRun> ByHandAsync(params ProvidedEnvironment[] environments) =>
        ByHandAsync([], [], [], environments);

    private static Task<CommandRun> ByHandAsync(
        string[] repositorySecrets,
        string[] repositoryVariables,
        params ProvidedEnvironment[] environments) =>
        ByHandAsync(repositorySecrets, repositoryVariables, [], environments);

    private static Task<CommandRun> ByHandAsync(
        string[] repositorySecrets,
        string[] repositoryVariables,
        string[] named,
        params ProvidedEnvironment[] environments) =>
        RunAsync(
            [Repository, .. named],
            [],
            async answers =>
            {
                var repository = Path.Combine(answers, "repos", Repository);
                await WriteAsync(
                    Path.Combine(repository, "actions", "secrets.json"),
                    Listing("secrets", repositorySecrets));
                await WriteAsync(
                    Path.Combine(repository, "actions", "variables.json"),
                    Listing("variables", repositoryVariables));
                foreach (var environment in environments)
                {
                    var path = Path.Combine(repository, "environments", environment.Name);
                    await WriteAsync(
                        Path.Combine(path, "secrets.json"),
                        environment.Unreadable ? "forbidden" : Listing("secrets", environment.Secrets));
                    await WriteAsync(Path.Combine(path, "variables.json"), Listing("variables", environment.Variables));
                }
            });

    private static string Listing(
        string kind,
        IEnumerable<string> names)
    {
        JsonArray items = [];
        foreach (var name in names)
        {
            items.Add(new JsonObject { ["name"] = name });
        }

        return new JsonObject { ["total_count"] = items.Count, [kind] = items }.ToJsonString();
    }

    private static async Task WriteAsync(
        string path,
        string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, content);
    }

    private static async Task<CommandRun> RunAsync(
        string[] arguments,
        Dictionary<string, string> environment,
        Func<string, Task> answer)
    {
        var directory = Directory.CreateTempSubdirectory("deploy-parameters-");
        try
        {
            var answers = Directory.CreateDirectory(Path.Combine(directory.FullName, "answers")).FullName;
            await answer(answers);

            var bin = Directory.CreateDirectory(Path.Combine(directory.FullName, "bin"));
            var gh = Path.Combine(bin.FullName, "gh");
            await File.WriteAllTextAsync(gh, """
                #!/usr/bin/env bash
                [ "$1" = api ] || { echo "stub gh: only 'gh api [--paginate] <path>' is answered, not: $*" >&2; exit 2; }
                shift
                [ "$1" != --paginate ] || shift
                path="${1#/}"
                path="${path%%\?*}"
                file="$GH_STUB_ANSWERS/$path.json"
                [ -f "$file" ] || { echo 'gh: Not Found (HTTP 404)' >&2; exit 1; }
                [ "$(cat "$file")" != forbidden ] || { echo 'gh: Resource not accessible by personal access token (HTTP 403)' >&2; exit 1; }
                cat "$file"
                """);
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            var start = new ProcessStartInfo("bash")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = Root,
            };
            start.ArgumentList.Add(Script);
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            var inherited = start.Environment.Keys.Where(key => key.StartsWith(
                "Parameters__",
                StringComparison.Ordinal));
            foreach (var name in inherited.ToList())
            {
                start.Environment.Remove(name);
            }

            foreach (var (name, value) in environment)
            {
                start.Environment[name] = value;
            }

            start.Environment["PATH"] = $"{bin.FullName}:{Environment.GetEnvironmentVariable("PATH")}";
            start.Environment["GH_STUB_ANSWERS"] = answers;

            using var limit = new CancellationTokenSource(Timeout);
            using var process = Process.Start(start) ?? throw new InvalidOperationException("bash did not start.");
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return new CommandRun(process.ExitCode, await output, await error);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [GeneratedRegex(@"(?<name>Parameters__[a-z0-9-]+):")]
    private static partial Regex ParameterName();

    [GeneratedRegex(@"\$\{\{\s*(?<kind>secrets|vars)\.(?<name>[A-Z0-9_]+)\s*\}\}")]
    private static partial Regex Reference();

    [GeneratedRegex(@"^  [A-Za-z0-9_-]+:\s*$")]
    private static partial Regex JobStart();

    private sealed class ProvidedEnvironment(
        string name,
        List<string> secrets,
        List<string> variables)
    {
        public string Name { get; } = name;

        public List<string> Secrets { get; } = secrets;

        public List<string> Variables { get; } = variables;

        /// <summary>Whether <c>gh api</c> refuses to list the environment's secrets (HTTP 403), as for a token without access.</summary>
        public bool Unreadable { get; set; }
    }
}

using System.Diagnostics;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/integration-shard.sh</c>, which splits this project's test classes over the CI's parallel
/// integration jobs (#519). Every class the test host lists runs in exactly one shard, so a shard never drops a class and
/// no class runs twice; the last shard runs whatever the others do not, so a class the plan cannot see still runs there.
/// </summary>
public class IntegrationShardsTests
{
    private static readonly string Script = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        "..",
        ".github",
        "scripts",
        "integration-shard.sh"));

    private static readonly string Host = Path.Combine(AppContext.BaseDirectory, "Integration.Tests");

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Every_listed_test_class_is_planned_for_exactly_one_shard(int count)
    {
        var listed = await ListedClassesAsync();
        var plan = await RunAsync("plan", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        plan.ExitCode.ShouldBe(0, plan.Output + plan.Error);

        var planned = Lines(plan.Output).Select(line => line.Split(' ', 2)).ToList();
        planned.Select(parts => parts[1]).ShouldBe(
            listed,
            ignoreOrder: true,
            "the plan dropped or repeated a test class");
        planned.Select(parts => int.Parse(
            parts[0],
            System.Globalization.CultureInfo.InvariantCulture)).Distinct().Order()
            .ShouldBe(Enumerable.Range(1, count), "a shard has no test class");
    }

    [Fact]
    public async Task The_test_classes_are_spread_so_no_shard_takes_most_of_the_measured_time()
    {
        var plan = await RunAsync("plan", "3");
        plan.ExitCode.ShouldBe(0, plan.Output + plan.Error);

        var outages = Lines(plan.Output)
            .Where(line => line.EndsWith(
                ".OrganisationInvitationMailOutageTests",
                StringComparison.Ordinal) || line.EndsWith(
                    ".OrganisationErasureMailOutageTests",
                    StringComparison.Ordinal))
            .Select(line => line.Split(' ', 2)[0])
            .ToList();
        outages.Count.ShouldBe(2);
        outages.Distinct().Count().ShouldBe(
            2,
            "the two mail outage classes, which run alone and take the longest, share a shard");
    }

    [Theory]
    [InlineData("0", "3")]
    [InlineData("4", "3")]
    [InlineData("x", "3")]
    public async Task A_shard_outside_the_count_is_refused(
        string shard,
        string count)
    {
        var run = await RunAsync("run", shard, count, Path.GetTempPath());

        run.ExitCode.ShouldBe(2, run.Output + run.Error);
        run.Error.ShouldContain("shard");
    }

    /// <summary>
    /// #521: with more shards than classes, a shard below the count has no class planned. Given no filter, it would run
    /// every class of the project twice over, silently; it stops instead, naming the shard, before <c>dotnet test</c>.
    /// The host lists two classes and <c>dotnet</c> is a stub that only says it ran, so nothing real starts either way.
    /// </summary>
    [Fact]
    public async Task A_shard_with_no_class_planned_stops_before_running_the_tests()
    {
        using var stubs = new StubTools();

        var run = await RunAsync(stubs.Environment, "run", "3", "4", stubs.Directory);

        run.ExitCode.ShouldBe(1, run.Output + run.Error);
        run.Error.ShouldContain("shard 3 of 4");
        run.Output.ShouldNotContain(
            StubTools.DotnetRan,
            Case.Sensitive,
            "dotnet test started for a shard with no class planned");
    }

    /// <summary>#521: a shard that has classes planned still runs them, so the guard stops only an empty shard.</summary>
    [Fact]
    public async Task A_shard_with_classes_planned_runs_them()
    {
        using var stubs = new StubTools();

        var run = await RunAsync(stubs.Environment, "run", "1", "4", stubs.Directory);

        run.ExitCode.ShouldBe(0, run.Output + run.Error);
        run.Output.ShouldContain(StubTools.DotnetRan);
        run.Output.ShouldContain("--filter-class");
    }

    private static async Task<List<string>> ListedClassesAsync()
    {
        var run = await ProcessAsync(new Dictionary<string, string>(StringComparer.Ordinal), Host, "-list", "classes");
        run.ExitCode.ShouldBe(0, run.Error);
        return Lines(run.Output).Where(line => line.StartsWith(
            "SmartSolutionsLab.",
            StringComparison.Ordinal)).ToList();
    }

    private static Task<CommandRun> RunAsync(params string[] arguments) =>
        ProcessAsync(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["INTEGRATION_TESTS_HOST"] = Host },
            "bash",
            [Script, .. arguments]);

    private static Task<CommandRun> RunAsync(
        IReadOnlyDictionary<string, string> environment,
        params string[] arguments) =>
        ProcessAsync(environment, "bash", [Script, .. arguments]);

    private static string[] Lines(string output) =>
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static async Task<CommandRun> ProcessAsync(
        IReadOnlyDictionary<string, string> environment,
        string command,
        params string[] arguments)
    {
        var start = new ProcessStartInfo(command)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        using var limit = new CancellationTokenSource(Timeout);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{command} did not start.");
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        return new CommandRun(process.ExitCode, await output, await error);
    }
}

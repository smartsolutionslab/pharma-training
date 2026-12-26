using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/integration-shard.sh</c>, which splits this project's test classes over the CI's parallel
/// integration jobs (#519). Every class the test host lists runs in exactly one shard, so a shard never drops a class and
/// no class runs twice; the last shard runs whatever the others do not, so a class the plan cannot see still runs there.
/// Given a selection (#784, docs/adr/0066), the shards run the classes of its modules, the All classes and the classes it
/// names, and no other. <c>select</c> makes the selection and the number of shards from affected.sh's output; CI's
/// changes job has no build, so it reads the traits in the sources, and these tests hold that against the test host.
/// </summary>
[Trait("Module", "All")]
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

    /// <summary>What <c>select</c> says when no integration test class runs.</summary>
    private static readonly string[] NoClassRuns =
    [
        "integration=false",
        "integration-shards=[]",
        """integration-selection={"modules":[],"classes":[]}""",
    ];

    public static TheoryData<string> Modules =>
        [.. Directory.EnumerateDirectories(Path.GetFullPath(Path.Combine(
            Path.GetDirectoryName(Script)!,
            "..",
            "..",
            "src",
            "Modules"))).Select(directory => Path.GetFileName(directory))];

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Every_listed_test_class_is_planned_for_exactly_one_shard(int count)
    {
        var listed = await ListedClassesAsync();
        var plan = await RunAsync("plan", count.ToString(CultureInfo.InvariantCulture));
        plan.ExitCode.ShouldBe(0, plan.Output + plan.Error);

        var planned = Lines(plan.Output).Select(line => line.Split(' ', 2)).ToList();
        planned.Select(parts => parts[1]).ShouldBe(
            listed,
            ignoreOrder: true,
            "the plan dropped or repeated a test class");
        planned.Select(parts => int.Parse(
            parts[0],
            CultureInfo.InvariantCulture)).Distinct().Order()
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

    /// <summary>
    /// A module's change runs the classes tagged with it and the All classes, as the plan reads them from the test host,
    /// as <c>select</c> reads them from the sources, and as the assembly's own attributes say.
    /// </summary>
    [Theory]
    [MemberData(nameof(Modules))]
    public async Task A_modules_change_runs_its_classes_and_the_all_classes_and_no_other(string module)
    {
        var expected = ClassesOf(traits => traits.Contains($"Module={module}") || traits.Contains("Module=All"));
        expected.ShouldContain(nameof(HostTests));
        expected.ShouldNotContain(nameof(BoardNextTests), "a class of the platform alone");

        var selected = await SelectAsync(Partial(modules: [module]));
        var plan = await RunAsync("plan", "1", Selection([module], []));

        plan.ExitCode.ShouldBe(0, plan.ToString());
        PlannedClasses(plan).ShouldBe(expected, ignoreOrder: true, "the test host's traits");
        selected.ExitCode.ShouldBe(0, selected.ToString());
        SelectedClasses(selected).ShouldBe(expected, ignoreOrder: true, "the traits read in the sources");
        Lines(selected.Output)[2].ShouldBe($"integration-selection={Selection([module], [])}");
    }

    /// <summary>The shards follow the selected classes' measured time; Organisation holds most of it, any other module little.</summary>
    [Theory]
    [InlineData("Learning", "[1]")]
    [InlineData("Editorial", "[1]")]
    [InlineData("Organisation", "[1,2]")]
    public async Task A_modules_change_gets_as_many_shards_as_its_classes_need(
        string module,
        string shards)
    {
        var selected = await SelectAsync(Partial(modules: [module]));

        selected.ExitCode.ShouldBe(0, selected.ToString());
        Lines(selected.Output).Take(2).ShouldBe(["integration=true", $"integration-shards={shards}"]);
    }

    /// <summary>A changed class runs whatever its trait: one of the platform's runs in no module's selection.</summary>
    [Fact]
    public async Task A_changed_class_runs_beside_the_modules_classes_or_alone()
    {
        const string Changed = nameof(BoardNextTests);

        var alone = await RunAsync("plan", "1", Selection([], [Changed]));
        var beside = await RunAsync("plan", "1", Selection(["Learning"], [Changed, nameof(LearningMediaTests)]));
        var selected = await SelectAsync(Partial(classes: [Changed]));

        PlannedClasses(alone).ShouldBe([Changed], alone.ToString());
        PlannedClasses(beside).ShouldBe(
            [
                Changed,
                .. ClassesOf(traits => traits.Contains("Module=Learning") || traits.Contains("Module=All")),
            ],
            ignoreOrder: true,
            "a class selected twice runs once, and nothing else runs");
        Lines(selected.Output).ShouldBe(
            [
                "integration=true",
                "integration-shards=[1]",
                $"integration-selection={Selection([], [Changed])}",
            ],
            selected.ToString());
    }

    /// <summary>
    /// A test source that reads a changed document is itself a class, or a helper, which stands for the classes that use
    /// it, as ErrorCodeCatalog, which reads the error codes' export, does. One of another test project is the unit job's.
    /// </summary>
    [Fact]
    public async Task The_readers_of_a_changed_document_run_a_helper_through_the_classes_that_use_it()
    {
        var selected = await SelectAsync(Partial(docTests:
        [
            "tests/Architecture.Tests/Rules/WorkflowActionsArePinned.cs",
            "tests/Integration.Tests/AppHostEdgeTests.cs",
            "tests/Integration.Tests/StubTools.cs",
        ]));

        SelectedClasses(selected).ShouldBe(
            [nameof(AppHostEdgeTests), nameof(IntegrationShardsTests)],
            ignoreOrder: true,
            selected.ToString());
    }

    /// <summary>A reader no class uses is unknown, and what is unknown runs everything (docs/adr/0066, row 10).</summary>
    [Fact]
    public async Task A_reader_of_a_changed_document_that_no_class_uses_runs_every_class()
    {
        var selected = await SelectAsync(Partial(
            modules: ["Learning"],
            docTests: [$"tests/Integration.Tests/{Guid.CreateVersion7():N}.json"]));

        selected.ExitCode.ShouldBe(0, selected.ToString());
        Lines(selected.Output).ShouldBe(
            ["integration=true", "integration-shards=[1,2,3]", "integration-selection=full"],
            selected.ToString());
    }

    /// <summary>No class runs for a change that reaches no module and no class here, whatever other tests it runs.</summary>
    [Fact]
    public async Task A_change_that_reaches_no_integration_test_runs_none()
    {
        var none = await SelectAsync(Affected("none", backend: false, [], [], []));
        var webAlone = await SelectAsync(Affected("partial", backend: false, ["Learning"], [], []));
        var anotherProjects = await SelectAsync(Partial(docTests: ["tests/Architecture.Tests/Rules/ReadmeRule.cs"]));

        Lines(none.Output).ShouldBe(NoClassRuns, none.ToString());
        Lines(webAlone.Output).ShouldBe(NoClassRuns, webAlone.ToString());
        Lines(anotherProjects.Output).ShouldBe(NoClassRuns, anotherProjects.ToString());
    }

    /// <summary>A full run runs every class the test host lists, in three shards, planned as without a selection.</summary>
    [Fact]
    public async Task A_full_run_runs_every_class_as_it_did_without_a_selection()
    {
        var selected = await SelectAsync(Affected("full", backend: true, ["Learning"], [], []));
        var plan = await RunAsync("plan", "3");
        var planOfFull = await RunAsync("plan", "3", "full");

        Lines(selected.Output).ShouldBe(
            ["integration=true", "integration-shards=[1,2,3]", "integration-selection=full"],
            selected.ToString());
        SelectedClasses(selected).ShouldBe(ClassesOf(_ => true), ignoreOrder: true);
        plan.ExitCode.ShouldBe(0, plan.ToString());
        planOfFull.Output.ShouldBe(plan.Output);
    }

    /// <summary>
    /// With a selection every shard names its own classes: a last shard that ran whatever the others do not would run the
    /// classes the change does not need. Together the shards run the plan, each class once.
    /// </summary>
    [Fact]
    public async Task The_shards_of_a_selection_run_its_classes_each_once_and_no_other()
    {
        using var stubs = new StubTools();
        var environment = new Dictionary<string, string>(stubs.Environment, StringComparer.Ordinal)
        {
            ["INTEGRATION_TESTS_HOST"] = Host,
        };
        var selection = Selection(["Organisation"], []);

        List<string> filtered = [];
        foreach (var shard in new[] { "1", "2" })
        {
            var run = await RunAsync(environment, "run", shard, "2", stubs.Directory, selection);
            run.ExitCode.ShouldBe(0, run.ToString());
            run.Output.ShouldNotContain("--filter-not-class", Case.Sensitive);
            var words = run.Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            filtered.AddRange(words
                .Where((_, index) => index > 0 && words[index - 1] == "--filter-class")
                .Select(name => name[(name.LastIndexOf('.') + 1)..]));
        }

        filtered.ShouldBe(
            ClassesOf(traits => traits.Contains("Module=Organisation") || traits.Contains("Module=All")),
            ignoreOrder: true);
    }

    /// <summary>A selection that would run less than it says stops the shard instead, naming what is wrong.</summary>
    [Theory]
    [InlineData("""{"modules":[],"classes":["NoSuchTests"]}""", "NoSuchTests")]
    [InlineData("""{"modules":[],"classes":[]}""", "no class")]
    [InlineData("""{"modules":["Learning"]}""", "neither full nor")]
    [InlineData("", "neither full nor")]
    [InlineData("everything", "neither full nor")]
    public async Task A_selection_the_plan_cannot_follow_stops_before_running_the_tests(
        string selection,
        string named)
    {
        using var stubs = new StubTools();
        var environment = new Dictionary<string, string>(stubs.Environment, StringComparer.Ordinal)
        {
            ["INTEGRATION_TESTS_HOST"] = Host,
        };

        var run = await RunAsync(environment, "run", "1", "1", stubs.Directory, selection);

        run.ExitCode.ShouldBe(1, run.ToString());
        run.Error.ShouldContain(named, Case.Sensitive);
        run.Output.ShouldNotContain(StubTools.DotnetRan, Case.Sensitive);
    }

    /// <summary>
    /// A class without a trait fails the selection, naming it: which change needs it is unknown, and the test that would
    /// say so may not be in the run. Four shards are the most, however long the classes take.
    /// </summary>
    [Fact]
    public async Task A_class_without_a_trait_fails_the_selection_and_four_shards_are_the_most()
    {
        using var tree = new ShardTree(Script, "Learning");
        tree.Write("FirstTests.cs", "[Trait(\"Module\", \"Learning\")]\npublic class FirstTests\n{\n    [Fact]\n");
        tree.Write("SecondTests.cs", "[Trait(\"Module\", \"All\")]\npublic class SecondTests\n{\n    [Fact]\n");
        tree.Write("ThirdTests.cs", "[Trait(\"Module\", \"All\")]\npublic class ThirdTests\n{\n    [Fact]\n");
        tree.Write("FourthTests.cs", "[Trait(\"Module\", \"All\")]\npublic class FourthTests\n{\n    [Fact]\n");
        tree.Write("FifthTests.cs", "[Trait(\"Module\", \"All\")]\npublic class FifthTests\n{\n    [Theory]\n");
        tree.Write("shard-weights.txt", "# seconds\n9000 FirstTests\n");

        var tagged = await SelectAsync(Partial(modules: ["Learning"]), tree.Script);
        tree.Write("SixthTests.cs", "public class SixthTests\n{\n    [Fact]\n");
        var untagged = await SelectAsync(Partial(modules: ["Learning"]), tree.Script);

        tagged.ExitCode.ShouldBe(0, tagged.ToString());
        Lines(tagged.Output)[1].ShouldBe("integration-shards=[1,2,3,4]", tagged.ToString());
        untagged.ExitCode.ShouldBe(1, untagged.ToString());
        untagged.Error.ShouldContain("SixthTests", Case.Sensitive);
        untagged.Error.ShouldNotContain("FirstTests", Case.Sensitive);
        untagged.Output.ShouldBeEmpty();
    }

    /// <summary>
    /// A trait no change can select fails the selection, naming the class and the trait (#842): a pull request that
    /// changes integration test classes alone runs none of the All classes, so <see cref="IntegrationClassTraitsTests"/>
    /// would not say so.
    /// </summary>
    [Theory]
    [InlineData("Module", "Biling")]
    [InlineData("Module", "learning")]
    [InlineData("Scope", "Shared")]
    public async Task A_trait_no_change_can_select_fails_the_selection(
        string name,
        string value)
    {
        using var tree = new ShardTree(Script, "Learning");
        tree.Write("FirstTests.cs", "[Trait(\"Module\", \"Learning\")]\npublic class FirstTests\n{\n    [Fact]\n");
        tree.Write("SecondTests.cs", "[Trait(\"Scope\", \"Platform\")]\npublic class SecondTests\n{\n    [Fact]\n");
        tree.Write("shard-weights.txt", "# seconds\n");
        var good = await SelectAsync(Partial(classes: ["FirstTests"]), tree.Script);
        tree.Write(
            "SecondTests.cs",
            $"[Trait(\"Module\", \"Learning\")]\n[Trait(\"{name}\", \"{value}\")]\npublic class SecondTests\n{{\n    [Fact]\n");

        var misspelt = await SelectAsync(Partial(classes: ["FirstTests"]), tree.Script);

        good.ExitCode.ShouldBe(0, good.ToString());
        misspelt.ExitCode.ShouldBe(1, misspelt.ToString());
        misspelt.Error.ShouldContain($"SecondTests {name}={value}", Case.Sensitive);
        misspelt.Error.ShouldNotContain("FirstTests", Case.Sensitive);
        misspelt.Output.ShouldBeEmpty();
    }

    /// <summary>What is not affected.sh's output selects nothing and fails, so the changes job does, and backend with it.</summary>
    [Theory]
    [InlineData("scope=partial\n")]
    [InlineData("scope=\nbackend=true\nmodules=[]\nintegration-classes=[]\ndoc-tests=[]\n")]
    [InlineData("scope=partial\nbackend=\nmodules=[]\nintegration-classes=[]\ndoc-tests=[]\n")]
    [InlineData("scope=partial\nbackend=true\nmodules=Learning\nintegration-classes=[]\ndoc-tests=[]\n")]
    public async Task An_output_that_is_not_affecteds_fails_the_selection(string affected)
    {
        var selected = await SelectAsync(affected);

        selected.ExitCode.ShouldBe(1, selected.ToString());
        selected.Output.ShouldBeEmpty();
    }

    /// <summary>The names of the test classes whose traits, each as <c>Name=Value</c>, meet the condition.</summary>
    private static List<string> ClassesOf(Func<List<string>, bool> condition) =>
        [.. typeof(IntegrationShardsTests).Assembly.GetExportedTypes()
            .Where(type => type.GetMethods().Any(method => method.IsDefined(typeof(FactAttribute))))
            .Where(type => condition(
                [.. type.GetCustomAttributes<TraitAttribute>().Select(trait => $"{trait.Name}={trait.Value}")]))
            .Select(type => type.Name)];

    private static List<string> PlannedClasses(CommandRun plan) =>
        [.. Lines(plan.Output).Select(line => line[(line.LastIndexOf('.') + 1)..])];

    /// <summary>The classes <c>select</c> names on stderr, <c>integration-shard.sh: selected &lt;class&gt; (&lt;seconds&gt; s)</c>.</summary>
    private static List<string> SelectedClasses(CommandRun selected) =>
        [.. Lines(selected.Error)
            .Select(line => line.Split(' '))
            .Where(words => words.Length > 2 && words[1] == "selected")
            .Select(words => words[2])];

    private static string Selection(
        string[] modules,
        string[] classes) =>
        $$"""{"modules":{{JsonSerializer.Serialize(modules)}},"classes":{{JsonSerializer.Serialize(classes)}}}""";

    private static string Partial(
        string[]? modules = null,
        string[]? classes = null,
        string[]? docTests = null) =>
        Affected("partial", backend: true, modules ?? [], classes ?? [], docTests ?? []);

    /// <summary>The eight lines affected.sh prints.</summary>
    private static string Affected(
        string scope,
        bool backend,
        string[] modules,
        string[] classes,
        string[] docTests) =>
        $"""
        scope={scope}
        backend={(backend ? "true" : "false")}
        web=false
        e2e=false
        modules={JsonSerializer.Serialize(modules)}
        integration-classes={JsonSerializer.Serialize(classes)}
        e2e-specs=[]
        doc-tests={JsonSerializer.Serialize(docTests)}

        """;

    /// <summary>
    /// Runs <c>select</c> on the given output of affected.sh, naming no test host; in a <see cref="ShardTree"/> there is
    /// no build either, as in CI's changes job.
    /// </summary>
    private static async Task<CommandRun> SelectAsync(
        string affected,
        string? script = null)
    {
        var file = Path.Combine(Path.GetTempPath(), $"affected-{Guid.CreateVersion7():N}");
        await File.WriteAllTextAsync(file, affected);
        try
        {
            var environment = new Dictionary<string, string>(StringComparer.Ordinal);
            return await ProcessAsync(environment, "bash", script ?? Script, "select", file);
        }
        finally
        {
            File.Delete(file);
        }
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

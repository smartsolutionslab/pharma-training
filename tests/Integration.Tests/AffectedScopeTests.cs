using System.Diagnostics;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/affected.sh &lt;base-ref&gt;</c>, or <c>--full</c>, which CI's <c>changes</c> job runs on a pull
/// request's merge ref so a run builds and tests only what the change affects (#782, docs/adr/0066). It prints eight
/// <c>key=value</c> lines for <c>$GITHUB_OUTPUT</c>: the scope (<c>none</c>, <c>partial</c> or <c>full</c>), the flags
/// <c>backend</c>, <c>web</c> and <c>e2e</c>, and four lists as compact JSON. Each test builds a throwaway repository
/// with two modules, Billing and Shipping, so the script can know no module by name; branches a pull request from main;
/// merges it with HEAD detached, as actions/checkout checks out a pull request; and runs the script there with
/// <c>HEAD^1</c>, the base branch as it was merged. Git and the script run without the developer's git configuration,
/// so hooks, signing or colours cannot change what git prints.
/// </summary>
public class AffectedScopeTests
{
    /// <summary>
    /// The throwaway repository's Markdown files. Their names are put together, so this file never names the project's
    /// own README or AGENTS document between quotes, the way a test that reads a document does: it would then count as
    /// reading them, and every change to either would run it.
    /// </summary>
    private const string Readme = "README" + ".md";

    private const string Agents = "AGENTS" + ".md";

    private const string Adr = "docs/adr/0001-first" + ".md";

    private const string Guide = "docs/guide" + ".md";

    private const string BillingInvoice = "src/Modules/Billing/Billing.Domain/Invoice.cs";

    private const string ShippingHost = "src/Services/Shipping/Host/Program.cs";

    private const string OpenApi = "web/app/openapi.json";

    private const string KernelGuard = "src/Kernel/Guard.cs";

    /// <summary>A full run: every flag set, every module at HEAD, and the lists empty.</summary>
    private const string Full = """scope=full backend=true web=true e2e=true modules=["Billing","Shipping"]""";

    private const string None = "scope=none";

    private const string BothSpecs = """e2e-specs=["web/app/e2e/billing.spec.ts","web/app/e2e/shell.spec.ts"]""";

    private const string Changed = "changed by the pull request\n";

    /// <summary>The empty git configuration every command reads instead of the developer's.</summary>
    private const string EmptyConfig = "empty.gitconfig";

    private static readonly string Script = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        "..",
        ".github",
        "scripts",
        "affected.sh"));

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private static readonly string[] Flags = ["backend", "web", "e2e"];

    private static readonly string[] Lists = ["modules", "integration-classes", "e2e-specs", "doc-tests"];

    /// <summary>The keys of the output, in the order the script prints them.</summary>
    private static readonly string[] Keys = ["scope", .. Flags, .. Lists];

    /// <summary>main before the pull request: two modules, their tests and pages, documents and shared code.</summary>
    private static readonly (string Path, string Content)[] BaseFiles =
    [
        (Readme, "# Project\n"),
        (Agents, "# Agent guide\n"),
        ("global.json", "{}\n"),
        (Adr, "# 1. First\n"),
        (Guide, "# Guide\n"),
        (".github/workflows/ci.yml", "name: ci\n"),
        (KernelGuard, "public static class Guard;\n"),
        ("src/Modules/Directory.Build.props", "<Project />\n"),
        (BillingInvoice, "public sealed class Invoice;\n"),
        ("src/Modules/Billing/Billing.Domain/InvoiceNumber.cs", "public sealed record InvoiceNumber;\n"),
        ("src/Modules/Shipping/Shipping.Domain/Shipment.cs", "public sealed class Shipment;\n"),
        ("src/Services/Billing/Host/Program.cs", "// Billing's service host\n"),
        (ShippingHost, "// Shipping's service host\n"),
        ("tests/Modules/Billing.Tests/InvoiceTests.cs", $"// Names are sentences ({Agents}).\n"),
        ("tests/Architecture.Tests/Rules/ReadmeRule.cs", $"var readme = Path.Combine(root, \"{Readme}\");\n"),
        ("tests/Integration.Tests/BillingInvoicesTests.cs", "public class BillingInvoicesTests;\n"),
        ("tests/Integration.Tests/Fixture.cs", "public class Fixture;\n"),
        ("web/package.json", "{}\n"),
        (OpenApi, "{}\n"),
        ("web/app/src/App.vue", "<template><RouterView /></template>\n"),
        ("web/app/src/modules/index.ts", "export const modules = [];\n"),
        ("web/app/src/modules/billing/BillingPage.vue", "<template><h1>Billing</h1></template>\n"),
        ("web/app/src/theme/guide.test.ts", $"const guide = readFileSync(resolve(root, '{Guide}'), 'utf8');\n"),
        ("web/app/e2e/billing.spec.ts", "test('billing', async () => {});\n"),
        ("web/app/e2e/shell.spec.ts", "test('shell', async () => {});\n"),
        ("web/app/e2e/signIn.ts", "export async function signIn() {}\n"),
    ];

    /// <summary>
    /// One path changed (appended to, or added), and what its row of the scope table selects. A key the case leaves out
    /// is false or <c>[]</c>. The first column is the row and what the path is.
    /// </summary>
    [Theory]
    [InlineData("1: a module's code", BillingInvoice, """scope=partial backend=true e2e=true modules=["Billing"]""")]
    [InlineData("2: a module's service host", ShippingHost, """scope=partial backend=true e2e=true modules=["Shipping"]""")]
    [InlineData("3: a module's unit tests", "tests/Modules/Billing.Tests/InvoiceTests.cs", """scope=partial backend=true modules=["Billing"]""")]
    [InlineData("4: an integration test class", "tests/Integration.Tests/BillingInvoicesTests.cs", """scope=partial backend=true integration-classes=["BillingInvoicesTests"]""")]
    [InlineData("10: a helper of the integration tests", "tests/Integration.Tests/Fixture.cs", Full)]
    [InlineData("5: a module's page", "web/app/src/modules/billing/BillingPage.vue", """scope=partial web=true e2e=true modules=["Billing"]""")]
    [InlineData("6: an end-to-end spec", "web/app/e2e/billing.spec.ts", """scope=partial e2e=true e2e-specs=["web/app/e2e/billing.spec.ts"]""")]
    [InlineData("7: the OpenAPI document", OpenApi, "scope=partial web=true")]
    [InlineData("8: the web app's shell", "web/app/src/App.vue", "scope=partial web=true e2e=true " + BothSpecs)]
    [InlineData("8: a file directly in modules/", "web/app/src/modules/index.ts", "scope=partial web=true e2e=true " + BothSpecs)]
    [InlineData("8: a page of no backend module", "web/app/src/modules/tax/TaxPage.vue", "scope=partial web=true e2e=true " + BothSpecs)]
    [InlineData("9: an ADR no test reads", Adr, None)]
    [InlineData("9: a document a test names only in a comment", Agents, None)]
    [InlineData("9: a document a .NET test reads", Readme, """scope=partial backend=true doc-tests=["tests/Architecture.Tests/Rules/ReadmeRule.cs"]""")]
    [InlineData("9: a document a web test reads", Guide, """scope=partial web=true doc-tests=["web/app/src/theme/guide.test.ts"]""")]
    [InlineData("10: the Kernel", KernelGuard, Full)]
    [InlineData("10: a file directly in src/Modules", "src/Modules/Directory.Build.props", Full)]
    [InlineData("10: another test project", "tests/Architecture.Tests/Rules/ReadmeRule.cs", Full)]
    [InlineData("10: a workflow", ".github/workflows/ci.yml", Full)]
    [InlineData("10: global.json", "global.json", Full)]
    [InlineData("10: a path no row knows", "tools/unknown.sh", Full)]
    public async Task A_pull_request_that_changes_one_path_runs_what_its_row_selects(
        string row,
        string path,
        string expected)
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, path), "HEAD^1");

        run.ExitCode.ShouldBe(0, $"{row}: {run}");
        run.Output.ShouldBe(Lines(expected), $"{row}: {run}");
        run.Error.ShouldContain($"affected.sh: {path}: ", Case.Sensitive, $"{row}: {run}");
    }

    [Fact]
    public async Task It_prints_eight_lines_for_GITHUB_OUTPUT_in_a_fixed_order()
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, BillingInvoice), "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(
            """
            scope=partial
            backend=true
            web=false
            e2e=true
            modules=["Billing"]
            integration-classes=[]
            e2e-specs=[]
            doc-tests=[]

            """,
            run.ToString());
    }

    [Fact]
    public async Task The_scope_of_several_paths_is_the_union_of_their_rows()
    {
        var run = await AffectedAsync(
            repository => ChangeAsync(repository, BillingInvoice, ShippingHost, OpenApi),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(
            Lines("""scope=partial backend=true web=true e2e=true modules=["Billing","Shipping"]"""),
            run.ToString());
    }

    [Fact]
    public async Task One_path_that_needs_a_full_run_makes_the_whole_run_full()
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, BillingInvoice, KernelGuard), "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(Full), run.ToString());
    }

    [Fact]
    public async Task Full_runs_everything_whatever_the_change()
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, Adr), "--full");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(Full), run.ToString());
    }

    [Fact]
    public async Task A_commit_main_gained_after_the_branch_point_is_not_the_pull_requests()
    {
        var run = await AffectedAsync(
            repository => ChangeAsync(repository, Adr),
            repository => ChangeAsync(repository, "src/Kernel/Clock.cs"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(None), run.ToString());
    }

    [Fact]
    public async Task A_file_renamed_out_of_a_module_counts_at_its_old_path_and_its_new_one()
    {
        var run = await AffectedAsync(
            repository => GitAsync(repository, "mv", BillingInvoice, "src/Kernel/Invoice.cs"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(Full), run.ToString());
        run.Error.ShouldContain($"affected.sh: {BillingInvoice}: ", Case.Sensitive, run.ToString());
        run.Error.ShouldContain("affected.sh: src/Kernel/Invoice.cs: ", Case.Sensitive, run.ToString());
    }

    /// <summary>Only the old path needs a full run; a diff that detects renames lists the new path alone.</summary>
    [Fact]
    public async Task A_file_renamed_into_a_module_still_counts_where_it_came_from()
    {
        var run = await AffectedAsync(
            repository => GitAsync(repository, "mv", KernelGuard, "src/Modules/Billing/Billing.Domain/Guard.cs"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(Full), run.ToString());
    }

    [Fact]
    public async Task A_renamed_integration_test_class_is_selected_by_its_new_name_alone()
    {
        var run = await AffectedAsync(
            repository => GitAsync(
                repository,
                "mv",
                "tests/Integration.Tests/BillingInvoicesTests.cs",
                "tests/Integration.Tests/BillingPaymentsTests.cs"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(
            Lines("""scope=partial backend=true integration-classes=["BillingPaymentsTests"]"""),
            run.ToString());
    }

    /// <summary>A deleted module is no directory of <c>src/Modules</c> at HEAD, so its paths match no module.</summary>
    [Fact]
    public async Task Deleting_a_module_makes_the_run_full()
    {
        var run = await AffectedAsync(
            repository => GitAsync(repository, "rm", "-r", "--quiet", "src/Modules/Shipping", "src/Services/Shipping"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(
            Lines("""scope=full backend=true web=true e2e=true modules=["Billing"]"""),
            run.ToString());
    }

    /// <summary>A list names only files at HEAD: a filter for a deleted spec would match no test.</summary>
    [Fact]
    public async Task A_deleted_spec_runs_the_end_to_end_tests_but_lists_no_spec()
    {
        var run = await AffectedAsync(
            repository => GitAsync(repository, "rm", "--quiet", "web/app/e2e/shell.spec.ts"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines("scope=partial e2e=true"), run.ToString());
        run.Error.ShouldContain("affected.sh: web/app/e2e/shell.spec.ts: ", Case.Sensitive, run.ToString());
    }

    [Fact]
    public async Task A_pull_request_that_changes_nothing_runs_nothing()
    {
        var run = await AffectedAsync(_ => Task.CompletedTask, "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(None), run.ToString());
    }

    [Fact]
    public async Task A_base_that_is_not_a_commit_fails_and_names_it()
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, BillingInvoice), "nope");

        run.ExitCode.ShouldBe(1, run.ToString());
        run.Output.ShouldBeEmpty(run.ToString());
        run.Error.ShouldContain("nope", Case.Sensitive, run.ToString());
    }

    /// <summary>The arguments, separated by spaces; none at all, an unknown option, or two bases.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("--fast")]
    [InlineData("HEAD^1 HEAD")]
    public async Task Anything_but_one_base_or_full_is_refused_with_its_usage(string arguments)
    {
        var run = await AffectedAsync(
            repository => ChangeAsync(repository, BillingInvoice),
            arguments.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        run.ExitCode.ShouldBe(2, run.ToString());
        run.Output.ShouldBeEmpty(run.ToString());
        run.Error.ShouldContain("Usage:", Case.Sensitive, run.ToString());
    }

    /// <summary>The eight lines a case expects, from the keys it names; a flag left out is false, a list [].</summary>
    private static string Lines(string expected)
    {
        var given = expected.Split(' ')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);
        var unknown = given.Keys.Except(Keys, StringComparer.Ordinal);
        unknown.ShouldBeEmpty($"A case names a key the script does not print: {expected}");
        given.ShouldContainKey("scope");
        return string.Concat(Keys.Select(key => $"{key}={given.GetValueOrDefault(key, Default(key))}\n"));
    }

    private static string Default(string key) => Flags.Contains(key, StringComparer.Ordinal) ? "false" : "[]";

    private static Task<CommandRun> AffectedAsync(
        Func<string, Task> pullRequest,
        params string[] arguments) =>
        AffectedAsync(pullRequest, null, arguments);

    /// <summary>
    /// Builds main, branches <c>pull-request</c> from it and lets <paramref name="pullRequest"/> change it in one
    /// commit (an empty one when it changes nothing); lets <paramref name="meanwhile"/> add a commit to main; merges
    /// the pull request into main with HEAD detached, as actions/checkout checks out a merge ref; and runs the script.
    /// </summary>
    private static async Task<CommandRun> AffectedAsync(
        Func<string, Task> pullRequest,
        Func<string, Task>? meanwhile,
        params string[] arguments)
    {
        var sandbox = Directory.CreateTempSubdirectory("affected-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(sandbox, EmptyConfig), string.Empty);
            var repository = Directory.CreateDirectory(Path.Combine(sandbox, "repository")).FullName;
            await GitAsync(repository, "init", "--quiet", "--initial-branch=main");
            await GitAsync(repository, "config", "user.email", "test@example.invalid");
            await GitAsync(repository, "config", "user.name", "Affected scope test");
            await GitAsync(repository, "config", "commit.gpgsign", "false");
            foreach (var (path, content) in BaseFiles)
            {
                var file = Path.Combine(repository, path);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                await File.WriteAllTextAsync(file, content);
            }

            await GitAsync(repository, "add", "--all");
            await GitAsync(repository, "commit", "--quiet", "--message", "chore: start");

            await GitAsync(repository, "switch", "--quiet", "--create", "pull-request");
            await pullRequest(repository);
            await GitAsync(repository, "add", "--all");
            await GitAsync(repository, "commit", "--quiet", "--allow-empty", "--message", "feat: the pull request");

            await GitAsync(repository, "switch", "--quiet", "main");
            if (meanwhile is not null)
            {
                await meanwhile(repository);
                await GitAsync(repository, "add", "--all");
                await GitAsync(repository, "commit", "--quiet", "--message", "feat: merged meanwhile");
            }

            await GitAsync(repository, "switch", "--quiet", "--detach", "main");
            await GitAsync(
                repository,
                "merge",
                "--quiet",
                "--no-ff",
                "--message",
                "Merge pull-request into main",
                "pull-request");
            return await RunAsync(repository, "bash", [Script, .. arguments]);
        }
        finally
        {
            Directory.Delete(sandbox, recursive: true);
        }
    }

    /// <summary>Appends a line to each path, or adds it.</summary>
    private static async Task ChangeAsync(
        string repository,
        params string[] paths)
    {
        foreach (var path in paths)
        {
            var file = Path.Combine(repository, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.AppendAllTextAsync(file, Changed);
        }
    }

    private static async Task<string> GitAsync(
        string repository,
        params string[] arguments)
    {
        var run = await RunAsync(repository, "git", arguments);
        run.ExitCode.ShouldBe(0, $"git {string.Join(' ', arguments)}: {run.Error}");
        return run.Output.Trim();
    }

    /// <summary>
    /// Runs a command in the repository with no <c>GIT_*</c> variable of the caller's and an empty global configuration
    /// and no system one, so the developer's hooks, signing, colours or a hook's <c>GIT_DIR</c> cannot reach it.
    /// </summary>
    private static async Task<CommandRun> RunAsync(
        string repository,
        string command,
        params string[] arguments)
    {
        var start = new ProcessStartInfo(command)
        {
            WorkingDirectory = repository,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        var inherited = start.Environment.Keys.Where(key => key.StartsWith("GIT_", StringComparison.Ordinal)).ToList();
        foreach (var name in inherited)
        {
            start.Environment.Remove(name);
        }

        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(Path.GetDirectoryName(repository)!, EmptyConfig);
        start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";

        using var limit = new CancellationTokenSource(Timeout);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{command} did not start.");
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        return new CommandRun(process.ExitCode, await output, await error);
    }
}

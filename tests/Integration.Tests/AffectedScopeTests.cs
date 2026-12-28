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
[Trait("Scope", "Platform")]
public class AffectedScopeTests
{
    /// <summary>
    /// The throwaway repository's files that the script looks for in the test sources: its documents and the web app's
    /// files outside the code rows. Their names are put together, so this file never names a file of the project's own
    /// (README, AGENTS, web/Dockerfile, the OpenAPI document, App, an index) between quotes, the way a test that reads
    /// a file does: it would then count as reading it, and every change to that file would run this class.
    /// </summary>
    private const string Readme = "READ" + "ME.md";

    private const string Agents = "AGEN" + "TS.md";

    private const string Adr = "docs/adr/0001-" + "first.md";

    private const string Guide = "docs/gui" + "de.md";

    private const string BillingInvoice = "src/Modules/Billing/Billing.Domain/Invoice.cs";

    private const string ShippingHost = "src/Services/Shipping/Host/Program.cs";

    private const string OpenApi = "web/app/openapi" + ".json";

    private const string WebDockerfile = "web/Docker" + "file";

    private const string WebDockerIgnore = "web/.docker" + "ignore";

    private const string ErrorCodes = "web/app/src/i18n/error-codes" + ".json";

    private const string WebPackage = "web/package" + ".json";

    private const string AppShell = "web/app/src/App" + ".vue";

    private const string ModulesIndex = "web/app/src/modules/index" + ".ts";

    private const string SignIn = "web/app/e2e/signIn" + ".ts";

    /// <summary>An end-to-end spec that reads the ADR, on main in one case only.</summary>
    private const string AdrSpec = "web/app/e2e/adr.spec.ts";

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
        (WebPackage, "{}\n"),
        (OpenApi, "{}\n"),
        (AppShell, "<template><RouterView /></template>\n"),
        (ModulesIndex, "export const modules = [];\n"),
        ("web/app/src/modules/billing/BillingPage.vue", "<template><h1>Billing</h1></template>\n"),
        ("web/app/src/theme/guide.test.ts", $"const guide = readFileSync(resolve(root, '{Guide}'), 'utf8');\n"),
        ("web/app/e2e/billing.spec.ts", "test('billing', async () => {});\n"),
        ("web/app/e2e/shell.spec.ts", "test('shell', async () => {});\n"),
        (SignIn, "export async function signIn() {}\n"),
    ];

    /// <summary>
    /// One path changed (appended to, or added), and what its row of the scope table selects. A key the case leaves out
    /// is false or <c>[]</c>. The first column is the row and what the path is.
    /// </summary>
    [Theory]
    [InlineData("1: a module's code", BillingInvoice, """scope=partial backend=true e2e=true modules=["Billing"]""")]
    [InlineData("2: a module's service host", ShippingHost, """scope=partial backend=true e2e=true modules=["Shipping"]""")]
    [InlineData("10: a service host of no module", "src/Services/Tax/Host/Program.cs", Full)]
    [InlineData("3: a module's unit tests", "tests/Modules/Billing.Tests/InvoiceTests.cs", """scope=partial backend=true modules=["Billing"]""")]
    [InlineData("10: a module's tests in a folder without .Tests", "tests/Modules/Billing/InvoiceTests.cs", Full)]
    [InlineData("10: the unit tests of no module", "tests/Modules/Tax.Tests/TaxTests.cs", Full)]
    [InlineData("4: an integration test class", "tests/Integration.Tests/BillingInvoicesTests.cs", """scope=partial backend=true integration-classes=["BillingInvoicesTests"]""")]
    [InlineData("10: a helper of the integration tests", "tests/Integration.Tests/Fixture.cs", Full)]
    [InlineData("10: a class in a folder of the integration tests", "tests/Integration.Tests/Sub/XTests.cs", Full)]
    [InlineData("5: a module's page", "web/app/src/modules/billing/BillingPage.vue", """scope=partial web=true e2e=true modules=["Billing"]""")]
    [InlineData("6: an end-to-end spec", "web/app/e2e/billing.spec.ts", """scope=partial web=true e2e=true e2e-specs=["web/app/e2e/billing.spec.ts"]""")]
    [InlineData("8: a spec in a folder of e2e/", "web/app/e2e/sub/x.spec.ts", """scope=partial web=true e2e=true e2e-specs=["web/app/e2e/billing.spec.ts","web/app/e2e/shell.spec.ts","web/app/e2e/sub/x.spec.ts"]""")]
    [InlineData("7: the OpenAPI document", OpenApi, "scope=partial web=true")]
    [InlineData("8: the web app's shell", AppShell, "scope=partial web=true e2e=true " + BothSpecs)]
    [InlineData("8: a file directly in modules/", ModulesIndex, "scope=partial web=true e2e=true " + BothSpecs)]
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

    /// <summary>
    /// A file of rows 7 and 8 that a test source reads runs that test as well as what its row selects, as a document
    /// of row 9 does: a reader under <c>tests/</c> sets backend, a web test sets web, and an end-to-end spec sets e2e
    /// and is listed in e2e-specs; every reader is listed in doc-tests. The reader is on main from the start and names
    /// the file the way the project's own readers do (WebBuildRunsOnTheNodeItShips, AppHostEdgeTests,
    /// ErrorCodesExportTests, OpenApiDocumentTests).
    /// </summary>
    [Theory]
    [InlineData("8: the web image's Dockerfile, which a .NET test reads", WebDockerfile, "tests/Architecture.Tests/Rules/WebBuildRunsOnTheNodeItShips.cs", "scope=partial backend=true web=true e2e=true " + BothSpecs + """ doc-tests=["tests/Architecture.Tests/Rules/WebBuildRunsOnTheNodeItShips.cs"]""")]
    [InlineData("8: the web image's ignore file, which a .NET test reads", WebDockerIgnore, "tests/Integration.Tests/AppHostEdgeTests.cs", "scope=partial backend=true web=true e2e=true " + BothSpecs + """ doc-tests=["tests/Integration.Tests/AppHostEdgeTests.cs"]""")]
    [InlineData("8: the error codes' export, which a .NET test reads", ErrorCodes, "tests/Architecture.Tests/ErrorCodesExportTests.cs", "scope=partial backend=true web=true e2e=true " + BothSpecs + """ doc-tests=["tests/Architecture.Tests/ErrorCodesExportTests.cs"]""")]
    [InlineData("7: the OpenAPI document, which a .NET test reads", OpenApi, "tests/Integration.Tests/OpenApiDocumentTests.cs", """scope=partial backend=true web=true doc-tests=["tests/Integration.Tests/OpenApiDocumentTests.cs"]""")]
    [InlineData("7: the OpenAPI document, which a web test reads", OpenApi, "web/app/src/api/openapi.test.ts", """scope=partial web=true doc-tests=["web/app/src/api/openapi.test.ts"]""")]
    [InlineData("7: the OpenAPI document, which an end-to-end spec reads", OpenApi, "web/app/e2e/api.spec.ts", """scope=partial web=true e2e=true e2e-specs=["web/app/e2e/api.spec.ts"] doc-tests=["web/app/e2e/api.spec.ts"]""")]
    public async Task A_web_file_a_test_reads_runs_that_test_as_well_as_its_row(
        string row,
        string path,
        string reader,
        string expected)
    {
        var run = await AffectedAsync(
            [(reader, Reading(reader, path))],
            repository => ChangeAsync(repository, path),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, $"{row}: {run}");
        run.Output.ShouldBe(Lines(expected), $"{row}: {run}");
        run.Error.ShouldContain($"affected.sh: {path}: ", Case.Sensitive, $"{row}: {run}");
    }

    [Fact]
    public async Task An_end_to_end_spec_that_reads_a_document_runs_and_is_listed()
    {
        var run = await AffectedAsync(
            [(AdrSpec, Reading(AdrSpec, Adr))],
            repository => ChangeAsync(repository, Adr),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(
            Lines("""scope=partial e2e=true e2e-specs=["web/app/e2e/adr.spec.ts"] doc-tests=["web/app/e2e/adr.spec.ts"]"""),
            run.ToString());
    }

    /// <summary>Row 5 compares a page's folder with the modules ignoring case and '-'.</summary>
    [Fact]
    public async Task A_page_folder_in_kebab_case_selects_the_module_it_spells()
    {
        var run = await AffectedAsync(
            [("src/Modules/CourseCatalog/CourseCatalog.Domain/Course.cs", "public sealed class Course;\n")],
            repository => ChangeAsync(repository, "web/app/src/modules/course-catalog/CourseCatalogPage.vue"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines("""scope=partial web=true e2e=true modules=["CourseCatalog"]"""), run.ToString());
    }

    /// <summary>The script may print the path escaped, so only the output is compared.</summary>
    [Theory]
    [InlineData("1: a module's code", "src/Modules/Billing/Billing.Domain/Invoice Line.cs", """scope=partial backend=true e2e=true modules=["Billing"]""")]
    [InlineData("5: a module's page", "web/app/src/modules/billing/Billing Page.vue", """scope=partial web=true e2e=true modules=["Billing"]""")]
    public async Task A_path_with_a_space_is_selected_by_its_row(
        string row,
        string path,
        string expected)
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, path), "HEAD^1");

        run.ExitCode.ShouldBe(0, $"{row}: {run}");
        run.Output.ShouldBe(Lines(expected), $"{row}: {run}");
    }

    /// <summary>
    /// A changed file's name reaches the job's log, where a line that starts with <c>::</c> is a workflow command. A
    /// path that holds a control character makes the run full, whatever its row, and is printed so that no control
    /// character reaches standard error raw: no line of it starts with <c>::</c>. The path is a document no test reads,
    /// which alone would run nothing.
    /// </summary>
    [Theory]
    [InlineData("a newline", "\n")]
    [InlineData("a carriage return", "\r")]
    [InlineData("a tab", "\t")]
    [InlineData("an escape", "\u001b")]
    [InlineData("a start of heading", "\u0001")]
    [InlineData("a delete", "\u007f")]
    public async Task A_path_with_a_control_character_runs_everything_and_reaches_the_log_escaped(
        string character,
        string control)
    {
        var path = $"docs/notes{control}::warning::x.md";

        var run = await AffectedAsync(repository => ChangeAsync(repository, path), "HEAD^1");

        var message = $"{character}: {Visible(run.ToString())}";
        run.ShouldSatisfyAllConditions(
            () => run.ExitCode.ShouldBe(0, message),
            () => run.Output.ShouldBe(Lines(Full), message),
            () => run.Error.Split('\n', '\r').ShouldNotContain(
                line => line.StartsWith("::", StringComparison.Ordinal),
                message),
            () => run.Error.Where(letter => char.IsControl(letter) && letter != '\n').ShouldBeEmpty(message));
    }

    /// <summary>
    /// A listed value that starts with '-' is listed as it is, never read as one of jq's options: jq 1.7 reads
    /// <c>-Archive</c> as options, prints its help and exits 0.
    /// </summary>
    [Fact]
    public async Task A_module_whose_name_starts_with_a_dash_is_listed_as_it_is()
    {
        var run = await AffectedAsync(
            [("src/Modules/-Archive/Archive.Domain/Record.cs", "public sealed class Record;\n")],
            repository => ChangeAsync(repository, "src/Modules/-Archive/Archive.Domain/Record.cs"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines("""scope=partial backend=true e2e=true modules=["-Archive"]"""), run.ToString());
    }

    /// <summary>jq 1.7 refuses <c>-SmokeTests</c> as an unknown option.</summary>
    [Fact]
    public async Task An_integration_class_whose_name_starts_with_a_dash_is_listed_as_it_is()
    {
        var run = await AffectedAsync(
            repository => ChangeAsync(repository, "tests/Integration.Tests/-SmokeTests.cs"),
            "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(
            Lines("""scope=partial backend=true integration-classes=["-SmokeTests"]"""),
            run.ToString());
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
        run.Output.ShouldBe(Lines("scope=partial web=true e2e=true"), run.ToString());
        run.Error.ShouldContain("affected.sh: web/app/e2e/shell.spec.ts: ", Case.Sensitive, run.ToString());
    }

    /// <summary>The search for readers splits at these characters, so it would never find such a file's name. A module's files,
    /// not documents: this file would read every document of a folder it quotes.</summary>
    [Theory]
    [InlineData("src/Modules/Billing/a'b.cs", @"src/Modules/Billing/a\'b.cs")]
    [InlineData("src/Modules/Billing/a`b.cs", @"src/Modules/Billing/a\`b.cs")]
    [InlineData("src/Modules/Billing/a\"b.cs", @"src/Modules/Billing/a\""b.cs")]
    [InlineData(@"src/Modules/Billing/a\b.cs", @"src/Modules/Billing/a\\b.cs")]
    [InlineData("src/Modules/Billing/a?b.cs", @"src/Modules/Billing/a\?b.cs")]
    [InlineData("src/Modules/Billing/a#b.cs", "src/Modules/Billing/a#b.cs")]
    [InlineData("src/Modules/Billing/a;b.cs", @"src/Modules/Billing/a\;b.cs")]
    public async Task A_path_with_a_character_the_search_for_readers_splits_at_runs_everything(
        string path,
        string logged)
    {
        var run = await AffectedAsync(repository => ChangeAsync(repository, path), "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(Full), run.ToString());
        run.Error.ShouldContain($"affected.sh: {logged}: full", Case.Sensitive, run.ToString());
    }

    /// <summary>A pull request without a change is not what the table was written for.</summary>
    [Fact]
    public async Task A_pull_request_that_changes_nothing_runs_everything()
    {
        var run = await AffectedAsync(_ => Task.CompletedTask, "HEAD^1");

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldBe(Lines(Full), run.ToString());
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

    /// <summary>
    /// A test source that reads <paramref name="path"/> the way the project's own do: a .NET test joins the path's
    /// parts with <c>Path.Combine</c>, a web test or spec names the path between quotes.
    /// </summary>
    private static string Reading(
        string reader,
        string path) => reader.EndsWith(".cs", StringComparison.Ordinal)
        ? $"var file = Path.Combine(root, {string.Join(", ", path.Split('/').Select(part => $"\"{part}\""))});\n"
        : $"const file = readFileSync(resolve(root, '{path}'), 'utf8');\n";

    /// <summary>The text with each control character but a newline written as an escape, for a failure message.</summary>
    private static string Visible(string text) => string.Concat(text.Select(letter =>
        char.IsControl(letter) && letter != '\n' ? $"\\u{(int)letter:x4}" : letter.ToString()));

    private static Task<CommandRun> AffectedAsync(
        Func<string, Task> pullRequest,
        params string[] arguments) =>
        AffectedAsync([], pullRequest, null, arguments);

    private static Task<CommandRun> AffectedAsync(
        Func<string, Task> pullRequest,
        Func<string, Task>? meanwhile,
        params string[] arguments) =>
        AffectedAsync([], pullRequest, meanwhile, arguments);

    private static Task<CommandRun> AffectedAsync(
        (string Path, string Content)[] alsoOnMain,
        Func<string, Task> pullRequest,
        params string[] arguments) =>
        AffectedAsync(alsoOnMain, pullRequest, null, arguments);

    /// <summary>
    /// Builds main from the base files and <paramref name="alsoOnMain"/>, branches <c>pull-request</c> from it and lets
    /// <paramref name="pullRequest"/> change it in one commit (an empty one when it changes nothing); lets
    /// <paramref name="meanwhile"/> add a commit to main; merges the pull request into main with HEAD detached, as
    /// actions/checkout checks out a merge ref; and runs the script.
    /// </summary>
    private static async Task<CommandRun> AffectedAsync(
        (string Path, string Content)[] alsoOnMain,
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
            foreach (var (path, content) in BaseFiles.Concat(alsoOnMain))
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

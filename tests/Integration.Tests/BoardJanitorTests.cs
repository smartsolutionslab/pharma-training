using System.Diagnostics;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/board/janitor.sh</c>, which the board's janitor workflow runs every hour. Besides returning lapsed
/// claims, it frees an issue labelled <c>agent:claimed</c> whose <c>agent/&lt;issue&gt;</c> branch is gone: the branch is
/// the lock, so such a label holds nothing, yet <c>next.sh</c> skips the issue for good (#130 kept it for eight days after
/// its pull request merged and GitHub deleted the branch). Each test copies the board scripts into a fresh repository
/// whose <c>origin</c> is a bare repository beside it, and answers <c>gh</c> with a stub that reads from files and
/// records every write.
/// </summary>
public class BoardJanitorTests
{
    private const string Repository = "owner/repository";

    // 2026-12-03T00:00:00Z, the janitor's "now" in every test (BOARD_NOW).
    private const long Now = 1796256000;

    private static readonly string Scripts = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        "..",
        ".github"));

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task A_claim_whose_branch_is_gone_without_a_pull_request_is_freed_and_returned_to_Todo()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id todo");
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id executor --clear");
        writes.ShouldContain(write => write.StartsWith(
            $"POST repos/{Repository}/issues/130/comments",
            StringComparison.Ordinal) && write.Contains(
            "agent/130",
            StringComparison.Ordinal));
        run.Output.ShouldContain("#130");
    }

    [Fact]
    public async Task Without_a_board_the_label_and_the_comment_still_free_the_claim()
    {
        using var board = await Board.CreateAsync(project: false);
        board.Claimed(130, "Claimed");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        writes.ShouldContain(write => write.StartsWith(
            $"POST repos/{Repository}/issues/130/comments",
            StringComparison.Ordinal));
        writes.ShouldNotContain(write => write.StartsWith("project ", StringComparison.Ordinal));
    }

    /// <summary>
    /// The lock is the branch's name, not a pull request that mentions the issue: a pull request from another branch (a
    /// developer's, or a session's) holds no claim, as it holds none for the lease. The claim is freed.
    /// </summary>
    [Fact]
    public async Task An_open_pull_request_from_a_branch_of_another_name_does_not_hold_the_claim()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        board.OpenPullRequests("claude/fix-130", "agent/1300", "agent/13");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
    }

    /// <summary>A pull request still open from the claim's branch name, from a fork or under the earlier name, keeps it.</summary>
    [Theory]
    [InlineData("agent/130")]
    [InlineData("agent/130-the-earlier-slug")]
    public async Task An_open_pull_request_from_the_claims_branch_keeps_the_claim(string head)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        board.OpenPullRequests(head);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("agent/130")]
    [InlineData("agent/130-the-earlier-slug")]
    public async Task A_claim_whose_branch_exists_is_left_to_the_lease(string branch)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchAsync(branch, "chore(board): claim #130", Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>
    /// #630 review: a claim whose branch is alive but whose label, Status or Executor were lost, as a janitor run that
    /// failed half-way through restoring a racing claim leaves it, gets them back from its branch on a later run. Only
    /// what the janitor itself can leave behind is repaired: a missing label, a Status of Todo or none, an empty Executor.
    /// </summary>
    [Fact]
    public async Task An_active_claim_that_lost_its_label_and_fields_gets_them_back_from_its_branch()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", labelled: false, executor: null);
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBe(
        [
            $"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed",
            "project item-edit --id item-130 --project-id project --field-id status --single-select-option-id claimed",
            "project item-edit --id item-130 --project-id project --field-id executor --text claude-cloud/lane-backend",
        ]);
    }

    /// <summary>
    /// #630 review, third round (approved by the owner): a claim whose pull request is open is mended as well. A janitor run
    /// that failed half-way through restoring a racing claim, before that claim opened its pull request, left it without
    /// its label, in Todo and without an executor, and the open pull request kept the first pass away from it.
    /// </summary>
    [Fact]
    public async Task An_active_claim_with_an_open_pull_request_that_lost_its_label_and_fields_gets_them_back()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", labelled: false, executor: null);
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);
        board.PullRequestOpenFrom("agent/130");
        board.OpenPullRequests("agent/130");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBe(
        [
            $"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed",
            "project item-edit --id item-130 --project-id project --field-id status --single-select-option-id claimed",
            "project item-edit --id item-130 --project-id project --field-id executor --text claude-cloud/lane-backend",
        ]);
    }

    /// <summary>A Status a person gives an active claim, such as In Review, and an Executor already set stay as they are.</summary>
    [Fact]
    public async Task An_active_claim_whose_status_a_person_set_is_left_as_it_is()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "In Review", executor: "codex-cloud/lane-frontend");
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>A claim that pushes the branch while the label is being removed is a claim: its label goes back on.</summary>
    [Fact]
    public async Task A_branch_that_appears_while_the_label_is_removed_gets_its_label_back()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchOnDeleteAsync("agent/130", "chore(board): claim #130");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed");
        writes[^2].ShouldBe("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id claimed");
        writes[^1].ShouldBe(
            "project item-edit --id item-130 --project-id project --field-id executor --text claude-cloud/lane-backend");
        writes.ShouldNotContain(
            write => write.StartsWith($"POST repos/{Repository}/issues/130/comments", StringComparison.Ordinal));
    }

    /// <summary>
    /// #592 review: a claim that pushes its branch while the janitor writes the board's fields is a claim too. Its label,
    /// its Claimed and its executor, read from the claim commit, go back on after the janitor's own writes.
    /// </summary>
    [Fact]
    public async Task A_claim_that_appears_while_the_fields_are_written_gets_its_label_status_and_executor_back()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchOnEditAsync("agent/130", "chore(board): claim #130");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed");
        writes[^2].ShouldBe("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id claimed");
        writes[^1].ShouldBe(
            "project item-edit --id item-130 --project-id project --field-id executor --text claude-cloud/lane-backend");
        writes.ShouldNotContain(
            write => write.StartsWith($"POST repos/{Repository}/issues/130/comments", StringComparison.Ordinal));
    }

    /// <summary>
    /// #592 review: a board write that fails leaves the label on, so the next run finds the branchless claim again and
    /// finishes. Before, the label went first, and a claim with neither label nor branch was never looked at again.
    /// </summary>
    [Fact]
    public async Task A_board_write_that_fails_keeps_the_label_so_the_next_run_finishes_the_cleanup()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        board.BoardWritesFail(true);

        await board.JanitorAsync();

        board.Writes().ShouldNotContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");

        board.BoardWritesFail(false);
        var again = await board.JanitorAsync();

        again.ExitCode.ShouldBe(0, again.ToString());
        var writes = board.Writes();
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id todo");
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id executor --clear");
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
    }

    /// <summary>An escalation stays with its developer: it is not put back in Todo and keeps its executor, as the lease does.</summary>
    [Theory]
    [InlineData("needs:decision")]
    [InlineData("agent:blocked")]
    public async Task An_escalated_claim_whose_branch_is_gone_loses_the_label_but_not_its_place_with_the_developer(string escalation)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", escalation);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id blocked");
        writes.ShouldNotContain(write => write.Contains("--single-select-option-id todo", StringComparison.Ordinal));
        writes.ShouldNotContain(write => write.Contains("--clear", StringComparison.Ordinal));
        writes.ShouldContain(write => write.StartsWith(
            $"POST repos/{Repository}/issues/130/comments",
            StringComparison.Ordinal));
    }

    /// <summary>Unknown is not "none": a lookup that fails leaves the issue as it is, and the run says so.</summary>
    [Theory]
    [InlineData("pulls")]
    [InlineData("issue")]
    public async Task A_failed_lookup_leaves_the_claim_untouched(string unavailable)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        if (unavailable == "pulls")
        {
            board.Unavailable($"repos/{Repository}/pulls?state=open&per_page=100&page=1");
        }
        else
        {
            board.Unavailable($"repos/{Repository}/issues/130");
        }

        var run = await board.JanitorAsync();

        board.Writes().ShouldBeEmpty();
        if (unavailable == "pulls")
        {
            run.ExitCode.ShouldNotBe(0, run.ToString());
        }
    }

    [Fact]
    public async Task A_claimed_issue_on_the_second_page_is_freed_and_pull_requests_in_the_list_are_not()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", page: 2, firstPageOfPullRequests: true);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        writes.ShouldNotContain(write => write.Contains("issues/1000/", StringComparison.Ordinal));
    }

    /// <summary>The lease as before: a branch without a push for longer than the lease is parked and its issue returned.</summary>
    [Fact]
    public async Task A_lapsed_claim_is_still_parked_and_returned_to_Todo()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(131, "Claimed");
        await board.PushBranchAsync("agent/131", "chore(board): claim #131", Now - (3 * 3600));

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        (await board.HeadSubjectAsync("agent/131")).ShouldBe("chore(board): release #131");
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/131/labels/agent%3Aclaimed ");
        writes.ShouldContain("project item-edit --id item-131 --project-id project --field-id status --single-select-option-id todo");
        writes.ShouldContain(write => write.StartsWith(
            $"POST repos/{Repository}/issues/131/comments",
            StringComparison.Ordinal) && write.Contains(
            "lapsed",
            StringComparison.Ordinal));
    }

    /// <summary>
    /// A repository holding the board scripts, its bare <c>origin</c> with a <c>main</c> branch, and a stub <c>gh</c> that
    /// answers <c>gh api &lt;path&gt;</c> and <c>gh project ...</c> reads from files (404 where none, 500 for
    /// "unavailable") and appends every write to a log, one line each.
    /// </summary>
    private sealed class Board : IDisposable
    {
        private readonly string root;
        private readonly string checkout;
        private readonly string answers;
        private readonly string log;
        private readonly bool project;
        private readonly JsonArray items = [];
        private readonly JsonArray pullRequests = [];

        private Board(
            string root,
            bool project)
        {
            this.root = root;
            this.project = project;
            checkout = Path.Combine(root, "checkout");
            answers = Path.Combine(root, "answers");
            log = Path.Combine(root, "writes.log");
            Directory.CreateDirectory(answers);
            File.WriteAllText(log, string.Empty);
            OpenPullRequests();
        }

        public static async Task<Board> CreateAsync(bool project = true)
        {
            var board = new Board(Directory.CreateTempSubdirectory("board-janitor-").FullName, project);
            var origin = Path.Combine(board.root, "origin.git");
            await RunGitAsync(board.root, "init", "--quiet", "--bare", "--initial-branch=main", origin);
            await RunGitAsync(board.root, "init", "--quiet", "--initial-branch=main", board.checkout);
            CopyDirectory(
                Path.Combine(Scripts, "scripts", "board"),
                Path.Combine(board.checkout, ".github", "scripts", "board"));
            File.Copy(Path.Combine(Scripts, "board.env"), Path.Combine(board.checkout, ".github", "board.env"));
            await board.GitAsync("add", "--all");
            await board.GitAsync("commit", "--quiet", "--message", "chore: start");
            await board.GitAsync("remote", "add", "origin", origin);
            await board.GitAsync("push", "--quiet", "origin", "main");
            board.WriteStub();
            board.Answer(
                "project/fields",
                JsonNode.Parse("""
                {"fields":[
                  {"id":"status","name":"Status","options":[{"id":"todo","name":"Todo"},{"id":"claimed","name":"Claimed"},{"id":"blocked","name":"Blocked"}]},
                  {"id":"executor","name":"Executor"}]}
                """)!);
            return board;
        }

        /// <summary>
        /// An open issue labelled <c>agent:claimed</c> (and any further labels; or without it, when not <paramref name="labelled"/>),
        /// listed on the given page, with this Status and Executor on the board.
        /// </summary>
        public void Claimed(
            int number,
            string status,
            string? label = null,
            int page = 1,
            bool firstPageOfPullRequests = false,
            bool labelled = true,
            string? executor = "claude-cloud/lane-backend")
        {
            var labels = new JsonArray(
                new JsonObject { ["name"] = "agent:ready" },
                new JsonObject { ["name"] = "lane:backend" });
            if (labelled)
            {
                labels.Insert(0, new JsonObject { ["name"] = "agent:claimed" });
            }

            if (label is not null)
            {
                labels.Add(new JsonObject { ["name"] = label });
            }

            var issue = new JsonObject { ["number"] = number, ["state"] = "open", ["labels"] = labels, ["assignees"] = new JsonArray() };
            Answer($"repos/{Repository}/issues/{number}", issue);

            JsonArray first = [];
            if (firstPageOfPullRequests)
            {
                // A full page of pull requests labelled agent:claimed (the issues list holds them too), none an issue.
                for (var pull = 1000; pull < 1100; pull++)
                {
                    first.Add(new JsonObject { ["number"] = pull, ["state"] = "open", ["labels"] = labels.DeepClone(), ["assignees"] = new JsonArray(), ["pull_request"] = new JsonObject() });
                }
            }

            JsonArray own = [issue.DeepClone()];
            if (page == 1)
            {
                Answer(IssuesPage(1), own);
            }
            else
            {
                Answer(IssuesPage(1), first);
                Answer(IssuesPage(2), own);
            }

            var item = new JsonObject { ["id"] = $"item-{number}", ["content"] = new JsonObject { ["url"] = $"https://github.com/{Repository}/issues/{number}" }, ["status"] = status };
            if (executor is not null)
            {
                item["executor"] = executor;
            }

            items.Add(item);
            Answer("project/items", new JsonObject { ["items"] = items.DeepClone() });
        }

        /// <summary>The repository's open pull requests, by head branch (any repository's, a fork's included).</summary>
        public void OpenPullRequests(params string[] heads)
        {
            pullRequests.Clear();
            var number = 400;
            foreach (var head in heads)
            {
                pullRequests.Add(new JsonObject { ["number"] = number++, ["state"] = "open", ["head"] = new JsonObject { ["ref"] = head } });
            }

            Answer($"repos/{Repository}/pulls?state=open&per_page=100&page=1", pullRequests);
        }

        /// <summary>Makes <c>gh api</c> fail on this path as GitHub does on a server error.</summary>
        public void Unavailable(string path)
        {
            var file = Path.Combine(answers, path + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "unavailable");
        }

        /// <summary>Pushes a branch to <c>origin</c> whose last commit, on top of <c>main</c>, has this subject and time.</summary>
        public async Task PushBranchAsync(
            string branch,
            string subject,
            long time)
        {
            var commit = await CommitAsync(subject, time);
            await GitAsync("push", "--quiet", "origin", $"{commit}:refs/heads/{branch}");
            Answer(
                $"repos/{Repository}/pulls?state=open&head={Uri.EscapeDataString($"owner:{branch}")}",
                new JsonArray());
        }

        /// <summary>Answers the first pass's lookup of the branch's open pull requests with one, under review.</summary>
        public void PullRequestOpenFrom(
            string branch)
        {
            Answer(
                $"repos/{Repository}/pulls?state=open&head={Uri.EscapeDataString($"owner:{branch}")}",
                new JsonArray(new JsonObject { ["number"] = 500, ["state"] = "open", ["head"] = new JsonObject { ["ref"] = branch } }));
        }

        /// <summary>Pushes the branch the first time anything is deleted through <c>gh api</c>, as a claim racing the janitor would.</summary>
        public async Task PushBranchOnDeleteAsync(
            string branch,
            string subject)
        {
            var commit = await CommitAsync(subject, Now);
            var hook = Path.Combine(answers, "on-delete");
            await File.WriteAllTextAsync(
                hook,
                $"#!/usr/bin/env bash\ngit -C '{checkout}' push --quiet origin '{commit}:refs/heads/{branch}'\nrm -f '{hook}'\n");
            MakeExecutable(hook);
        }

        /// <summary>Pushes the branch the first time a board field is written, as a claim racing the janitor's writes would.</summary>
        public async Task PushBranchOnEditAsync(
            string branch,
            string subject)
        {
            var commit = await CommitAsync(subject, Now);
            var hook = Path.Combine(answers, "on-edit");
            await File.WriteAllTextAsync(
                hook,
                $"#!/usr/bin/env bash\ngit -C '{checkout}' push --quiet origin '{commit}:refs/heads/{branch}'\nrm -f '{hook}'\n");
            MakeExecutable(hook);
        }

        /// <summary>Makes every board field write fail, as GitHub's project API does on a server error, or work again.</summary>
        public void BoardWritesFail(bool fail)
        {
            var marker = Path.Combine(answers, "item-edit-fails");
            if (fail)
            {
                File.WriteAllText(marker, string.Empty);
            }
            else
            {
                File.Delete(marker);
            }
        }

        public async Task<string> HeadSubjectAsync(string branch) =>
            await GitAsync("--git-dir", Path.Combine(root, "origin.git"), "log", "-1", "--format=%s", branch);

        /// <summary>Every write <c>gh</c> was asked for, in order.</summary>
        public string[] Writes() => File.ReadAllLines(log);

        public async Task<CommandRun> JanitorAsync()
        {
            var start = new ProcessStartInfo("bash")
            {
                WorkingDirectory = checkout,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(Path.Combine(checkout, ".github", "scripts", "board", "janitor.sh"));
            SetIdentity(start);
            start.Environment["PATH"] = $"{Path.Combine(root, "bin")}:{Environment.GetEnvironmentVariable("PATH")}";
            start.Environment["GITHUB_REPOSITORY"] = Repository;
            start.Environment["BOARD_NOW"] = Now.ToString(System.Globalization.CultureInfo.InvariantCulture);
            start.Environment["BOARD_PROJECT_OWNER"] = project ? "owner" : string.Empty;
            start.Environment["BOARD_PROJECT_NUMBER"] = project ? "1" : string.Empty;
            start.Environment["GH_STUB_ANSWERS"] = answers;
            start.Environment["GH_STUB_LOG"] = log;
            return await RunAsync(start);
        }

        public void Dispose() => Directory.Delete(root, recursive: true);

        private static string IssuesPage(int page) => $"repos/{Repository}/issues?state=open&labels=agent%3Aclaimed&per_page=100&page={page}";

        private static void CopyDirectory(
            string from,
            string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
            }
        }

        private static void MakeExecutable(string path)
        {
            // The scripts run under bash, so only a Unix runner reaches them; Windows has no execute bit to set.
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        /// <summary>A fixed identity, so a runner without a git identity can commit, park and claim.</summary>
        private static void SetIdentity(ProcessStartInfo start)
        {
            start.Environment["GIT_AUTHOR_NAME"] = "Board test";
            start.Environment["GIT_AUTHOR_EMAIL"] = "board@example.invalid";
            start.Environment["GIT_COMMITTER_NAME"] = "Board test";
            start.Environment["GIT_COMMITTER_EMAIL"] = "board@example.invalid";
        }

        private static async Task<string> RunGitAsync(
            string directory,
            params string[] arguments)
        {
            var start = new ProcessStartInfo("git")
            {
                WorkingDirectory = directory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in arguments)
            {
                start.ArgumentList.Add(argument);
            }

            SetIdentity(start);
            var run = await RunAsync(start);
            run.ExitCode.ShouldBe(0, $"git {string.Join(' ', arguments)}: {run.Error}");
            return run.Output.Trim();
        }

        private static async Task<CommandRun> RunAsync(ProcessStartInfo start)
        {
            using var limit = new CancellationTokenSource(Timeout);
            using var process = Process.Start(start) ?? throw new InvalidOperationException($"{start.FileName} did not start.");
            var output = process.StandardOutput.ReadToEndAsync(limit.Token);
            var error = process.StandardError.ReadToEndAsync(limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return new CommandRun(process.ExitCode, await output, await error);
        }

        private Task<string> GitAsync(params string[] arguments) => RunGitAsync(checkout, arguments);

        private async Task<string> CommitAsync(
            string subject,
            long time)
        {
            var date = $"@{time} +0000";
            var start = new ProcessStartInfo("git")
            {
                WorkingDirectory = checkout,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in new[] { "commit-tree", "main^{tree}", "-p", "main", "-m", $"{subject}\n\nAgent-Executor: claude-cloud/lane-backend" })
            {
                start.ArgumentList.Add(argument);
            }

            SetIdentity(start);
            start.Environment["GIT_AUTHOR_DATE"] = date;
            start.Environment["GIT_COMMITTER_DATE"] = date;
            var run = await RunAsync(start);
            run.ExitCode.ShouldBe(0, run.Error);
            return run.Output.Trim();
        }

        private void Answer(
            string path,
            JsonNode answer)
        {
            var file = Path.Combine(answers, path + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, answer.ToJsonString());
        }

        private void WriteStub()
        {
            var bin = Directory.CreateDirectory(Path.Combine(root, "bin"));
            var gh = Path.Combine(bin.FullName, "gh");
            File.WriteAllText(gh, """
                #!/usr/bin/env bash
                # Reads answer from $GH_STUB_ANSWERS/<path>.json; writes are appended to $GH_STUB_LOG as "<METHOD> <path> <fields>".
                answer() {
                  local file="$GH_STUB_ANSWERS/$1.json"
                  [ -f "$file" ] || { echo "gh: Not Found (HTTP 404): $1" >&2; exit 1; }
                  [ "$(cat "$file")" != unavailable ] || { echo "gh: Server Error (HTTP 500): $1" >&2; exit 1; }
                  cat "$file"
                }
                case "$1" in
                  api)
                    shift
                    method=GET
                    if [ "$1" = -X ]; then method="$2"; shift 2; fi
                    path="${1#/}"
                    shift
                    if [ "$method" = GET ]; then
                      [ "${1:-}" != --paginate ] || { echo "stub gh: --paginate is not answered: $path" >&2; exit 2; }
                      answer "$path"
                      exit 0
                    fi
                    echo "$method $path $*" >> "$GH_STUB_LOG"
                    if [ "$method" = DELETE ] && [ -x "$GH_STUB_ANSWERS/on-delete" ]; then "$GH_STUB_ANSWERS/on-delete"; fi
                    ;;
                  project)
                    case "$2" in
                      item-list) answer project/items ;;
                      field-list) answer project/fields ;;
                      view) echo '{"id":"project"}' ;;
                      item-edit)
                        shift 2
                        if [ -f "$GH_STUB_ANSWERS/item-edit-fails" ]; then echo "gh: Server Error (HTTP 502): item-edit" >&2; exit 1; fi
                        echo "project item-edit $*" >> "$GH_STUB_LOG"
                        if [ -x "$GH_STUB_ANSWERS/on-edit" ]; then "$GH_STUB_ANSWERS/on-edit"; fi
                        ;;
                      *) echo "stub gh: not answered: $*" >&2; exit 2 ;;
                    esac
                    ;;
                  *) echo "stub gh: not answered: $*" >&2; exit 2 ;;
                esac
                """);
            MakeExecutable(gh);
        }
    }
}

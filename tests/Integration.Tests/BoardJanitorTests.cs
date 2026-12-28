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
[Trait("Scope", "Platform")]
public class BoardJanitorTests
{
    private const string Repository = "owner/repository";

    // The executor every claim commit of the stub names (its Agent-Executor trailer), and the board shows by default.
    private const string Executor = "claude-cloud/lane-backend";

    /// <summary>Who posts next.sh's claim comments in these tests: a person who can push to the repository.</summary>
    private const string Developer = "developer";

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
    /// #632: a parked branch whose pull request is still open is not a claim, so a label left on its issue comes off. A
    /// release or escalation that stopped between parking and unlabelling, or a label put back by a run that raced the
    /// release, left it on for good: the open pull request kept the first pass away, the branch the second.
    /// </summary>
    [Fact]
    public async Task A_parked_branch_with_an_open_pull_request_loses_the_label_left_on_its_issue()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchAsync("agent/130", "chore(board): release #130", Now - 600);
        board.PullRequestOpenFrom("agent/130");
        board.OpenPullRequests("agent/130");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        board.Writes().ShouldNotContain($"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed");
    }

    /// <summary>
    /// #632: a branch that appears while the second pass frees a claim gets the label back only if it holds a claim. One
    /// that appears parked, a release racing the janitor, holds none.
    /// </summary>
    [Fact]
    public async Task A_branch_that_appears_parked_while_the_label_is_removed_does_not_get_the_label_back()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchOnDeleteAsync("agent/130", "chore(board): release #130");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        board.Writes().ShouldNotContain($"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed");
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
    /// #635, gap 3 of #632: each write is decided from a read of that issue taken just before it, never from the board
    /// read at the start of the run. A Status a person sets meanwhile is theirs and stays.
    /// </summary>
    [Fact]
    public async Task A_status_a_person_sets_during_the_run_is_not_overwritten()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        board.Claimed(131, "Claimed", "needs:decision");
        await board.ParkedBranchAsync("agent/130", 130, Now - 600);
        await board.ParkedBranchAsync("agent/131", 131, Now - 600);
        board.SetStatusOnFirstEdit(131, "In Review");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldNotContain(
            "project item-edit --id item-131 --project-id project --field-id status --single-select-option-id blocked");
        board.Field(131, "status").ShouldBe("In Review");
    }

    /// <summary>#635: In Progress, In Review and Done are a person's; the janitor frees the claim and leaves the Status.</summary>
    [Fact]
    public async Task A_branchless_claim_keeps_a_status_a_person_set()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "In Review");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        writes.ShouldNotContain(write => write.Contains("--single-select-option-id todo", StringComparison.Ordinal));
        board.Field(130, "status").ShouldBe("In Review");
    }

    /// <summary>#635: an Executor no claim of the issue named was set by someone else and stays.</summary>
    [Fact]
    public async Task A_branchless_claim_keeps_an_executor_no_claim_named()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", executor: "alice");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldNotContain("project item-edit --id item-130 --project-id project --field-id executor --clear");
        board.Field(130, "executor").ShouldBe("alice");
    }

    /// <summary>#635: a parked claim gives the label back but leaves a Status a person set.</summary>
    [Fact]
    public async Task A_parked_claim_keeps_a_status_a_person_set()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "In Review");
        await board.ParkedBranchAsync("agent/130", 130, Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        writes.ShouldNotContain(
            "project item-edit --id item-130 --project-id project --field-id status --single-select-option-id todo");
        board.Field(130, "status").ShouldBe("In Review");
    }

    /// <summary>
    /// #635, gap 1 of #632: a claim that appears while the janitor frees the issue, whose restore then fails half-way, is
    /// left active but shown as Todo. The next run derives every active claim, so it gets Claimed and its executor back.
    /// </summary>
    [Fact]
    public async Task A_racing_claim_whose_restore_failed_gets_Claimed_and_its_executor_on_the_next_run()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchOnEditAsync("agent/130", "chore(board): claim #130");
        board.BoardWritesFailFrom(3);

        await board.JanitorAsync();
        board.BoardWritesFail(false);
        board.ForgetWrites();
        var again = await board.JanitorAsync();

        again.ExitCode.ShouldBe(0, again.ToString());
        var writes = board.Writes();
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id claimed");
        writes.ShouldContain($"project item-edit --id item-130 --project-id project --field-id executor --text {Executor}");
        board.Labels(130).ShouldContain("agent:claimed");
    }

    /// <summary>
    /// #635, gap 4 of #632: a claim recorded while the janitor frees the issue (next.sh writes Claimed and its executor),
    /// whose Todo then lands after it and whose next write fails, is left active and shown as Todo. The next run gives it
    /// Claimed back. The janitor clears the executor first and writes Todo second, so the write that fails is the third.
    /// </summary>
    [Fact]
    public async Task A_claim_recorded_while_the_janitor_frees_it_is_repaired_after_a_failed_cleanup_write()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.ClaimOnFirstEditAsync("agent/130", 130);
        board.BoardWritesFailFrom(3);

        await board.JanitorAsync();
        board.BoardWritesFail(false);
        board.ForgetWrites();
        var again = await board.JanitorAsync();

        again.ExitCode.ShouldBe(0, again.ToString());
        board.Writes().ShouldContain(
            "project item-edit --id item-130 --project-id project --field-id status --single-select-option-id claimed");
        board.Field(130, "status").ShouldBe("Claimed");
    }

    /// <summary>#635: an active claim whose Status and Executor a person set keeps both.</summary>
    [Fact]
    public async Task An_active_claim_whose_status_and_executor_a_person_set_is_left_as_it_is()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "In Review", executor: "alice");
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>#635: an active claim that is escalated (escalate.sh in flight) or assigned to a person gets no write.</summary>
    [Theory]
    [InlineData("needs:decision", null)]
    [InlineData(null, "alice")]
    public async Task An_escalated_or_assigned_active_claim_gets_no_write(
        string? escalation,
        string? assignee)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", escalation, executor: string.Empty, labelled: false, assignee: assignee);
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>
    /// #635: an active claim missing its label gets it back; a release that parks the branch while the label goes on is
    /// seen when the janitor reads the branch again, and the issue ends without the label, in Todo.
    /// </summary>
    [Fact]
    public async Task A_release_racing_an_active_repair_leaves_no_label_on_the_parked_branch()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", labelled: false);
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);
        await board.ReleaseOnFirstLabelAsync("agent/130", 130);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldContain($"POST repos/{Repository}/issues/130/labels -f labels[]=agent:claimed");
        board.Labels(130).ShouldNotContain("agent:claimed");
        board.Field(130, "status").ShouldBe("Todo");
    }

    /// <summary>#635: an issue without the label and without a branch, still shown as Claimed, is shown as Todo again.</summary>
    [Fact]
    public async Task A_branchless_issue_shown_as_Claimed_without_its_label_returns_to_Todo()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", labelled: false);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        var writes = board.Writes();
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id status --single-select-option-id todo");
        writes.ShouldContain("project item-edit --id item-130 --project-id project --field-id executor --clear");
        writes.ShouldNotContain(write => write.Contains("/labels", StringComparison.Ordinal));
    }

    /// <summary>
    /// #653 review: an issue that is a candidate only because it shows Claimed keeps showing it until its cleanup is done.
    /// The executor is cleared first, so a run that stops after one write leaves Claimed, and the next run finishes.
    /// </summary>
    [Fact]
    public async Task A_branchless_issue_whose_cleanup_stopped_half_way_is_finished_on_the_next_run()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", labelled: false);
        board.BoardWritesFailFrom(2);

        await board.JanitorAsync();
        board.BoardWritesFail(false);
        var again = await board.JanitorAsync();

        again.ExitCode.ShouldBe(0, again.ToString());
        board.Field(130, "status").ShouldBe("Todo");
        board.Field(130, "executor").ShouldBeNull();
    }

    /// <summary>
    /// #653 review: an issue with a person assigned belongs to that person (AGENTS.md, without exception). Whatever its
    /// branch, parked, gone or lapsed, the janitor neither parks it nor writes its label or fields. escalate.sh assigns
    /// last, so a half-done escalation is not assigned yet and is still finished as escalated.
    /// </summary>
    [Theory]
    [InlineData("parked")]
    [InlineData("gone")]
    [InlineData("lapsed")]
    public async Task An_issue_assigned_to_a_person_is_left_to_them(string branch)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", assignee: "alice");
        if (branch == "parked")
        {
            await board.ParkedBranchAsync("agent/130", 130, Now - 600);
        }
        else if (branch == "lapsed")
        {
            await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - (3 * 3600));
        }

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
        board.Labels(130).ShouldContain("agent:claimed");
        if (branch == "lapsed")
        {
            (await board.HeadSubjectAsync("agent/130")).ShouldBe("chore(board): claim #130");
        }
    }

    /// <summary>
    /// #653 review: two overlapping runs can leave an issue with no branch, no label and Todo, but a claim's executor: the
    /// slower run writes the executor it planned after the faster one freed the issue. An executor on a Todo item makes
    /// the issue a candidate, so the next run clears it.
    /// </summary>
    [Fact]
    public async Task A_claims_executor_left_on_an_issue_in_Todo_is_cleared()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", labelled: false);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBe(["project item-edit --id item-130 --project-id project --field-id executor --clear"]);
        board.Field(130, "executor").ShouldBeNull();
    }

    /// <summary>
    /// #653 review: the same overlapping runs can leave a claim's executor on an issue whose Status a person set. The person's
    /// Status stays; an executor on any item makes the issue a candidate, so the next run clears the claim's.
    /// </summary>
    [Theory]
    [InlineData("In Review")]
    [InlineData("In Progress")]
    [InlineData("Done")]
    public async Task A_claims_executor_left_on_an_issue_whose_status_a_person_set_is_cleared(string status)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, status, labelled: false);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBe(["project item-edit --id item-130 --project-id project --field-id executor --clear"]);
        board.Field(130, "status").ShouldBe(status);
        board.Field(130, "executor").ShouldBeNull();
    }

    /// <summary>#653 review: an executor no claim of the issue named stays, Todo or not.</summary>
    [Fact]
    public async Task An_executor_a_person_set_on_an_issue_in_Todo_stays()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", executor: "alice", labelled: false);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>#635 (Q1: Blocked belongs to the scripts): Blocked without an escalation label is shown as Todo again.</summary>
    [Fact]
    public async Task A_branchless_issue_left_Blocked_without_an_escalation_returns_to_Todo()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Blocked", labelled: false);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Writes().ShouldContain(
            "project item-edit --id item-130 --project-id project --field-id status --single-select-option-id todo");
        board.Field(130, "status").ShouldBe("Todo");
    }

    /// <summary>
    /// #656: a board the janitor cannot read (no <c>BOARD_TOKEN</c>, an outage) stops only the field writes. The label is
    /// still derived from the branch, so <c>next.sh</c> does not skip a parked issue for as long as the board is broken,
    /// and the run ends failed so the error shows.
    /// </summary>
    [Fact]
    public async Task A_parked_labelled_issue_loses_its_label_when_the_board_cannot_be_read()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        await board.PushBranchAsync("agent/130", "chore(board): release #130", Now - 600);
        board.BoardReadsFailFrom(1);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        board.Labels(130).ShouldNotContain("agent:claimed");
        board.Writes().ShouldNotContain(write => write.StartsWith("project ", StringComparison.Ordinal));
    }

    /// <summary>#656: the lease parks, unlabels and comments while the board cannot be read.</summary>
    [Fact]
    public async Task A_lapsed_claim_is_parked_unlabelled_and_commented_on_when_the_board_cannot_be_read()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(131, "Claimed");
        await board.PushBranchAsync("agent/131", "chore(board): claim #131", Now - (3 * 3600));
        board.BoardReadsFailFrom(1);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        (await board.HeadSubjectAsync("agent/131")).ShouldBe("chore(board): release #131");
        board.Labels(131).ShouldNotContain("agent:claimed");
        board.Writes().ShouldContain(write => write.StartsWith(
            $"POST repos/{Repository}/issues/131/comments",
            StringComparison.Ordinal) && write.Contains(
            "lapsed",
            StringComparison.Ordinal));
        board.Writes().ShouldNotContain(write => write.StartsWith("project ", StringComparison.Ordinal));
    }

    /// <summary>#656: an active claim missing its label gets it back while the board cannot be read.</summary>
    [Fact]
    public async Task An_active_claim_missing_its_label_gets_it_back_when_the_board_cannot_be_read()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", labelled: false);
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);
        board.BoardReadsFailFrom(1);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        board.Labels(130).ShouldContain("agent:claimed");
        board.Writes().ShouldNotContain(write => write.StartsWith("project ", StringComparison.Ordinal));
    }

    /// <summary>
    /// #656: the run's snapshot was read, but the issue's fresh read before its writes fails. The claim is still freed by
    /// its label and comment, the fields are left to the next run, which finds the item by its Claimed, and the run fails.
    /// </summary>
    [Fact]
    public async Task A_branchless_claim_is_freed_when_its_fresh_board_read_fails()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        board.BoardReadsFailFrom(2);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        board.Labels(130).ShouldNotContain("agent:claimed");
        board.Writes().ShouldContain(write => write.StartsWith(
            $"POST repos/{Repository}/issues/130/comments",
            StringComparison.Ordinal));
        board.Writes().ShouldNotContain(write => write.StartsWith("project ", StringComparison.Ordinal));
        board.Field(130, "status").ShouldBe("Claimed");
    }

    /// <summary>
    /// #660, point 1: a board with more items than one read returns is a failed read, never "no status". An issue whose item
    /// lies past the limit read as not on the board, and its claim overwrote the Status a person set on every run.
    /// </summary>
    [Fact]
    public async Task A_board_larger_than_one_read_writes_no_field()
    {
        using var board = await Board.CreateAsync();
        board.ItemsBefore(1000);
        board.Claimed(130, "In Review");
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        board.Field(130, "status").ShouldBe("In Review");
        board.Writes().ShouldNotContain(write => write.StartsWith("project ", StringComparison.Ordinal));
    }

    /// <summary>
    /// #660, point 4: only a claim comment by someone who can push names an executor the janitor may clear. Anyone who can
    /// comment could otherwise add a person's own Executor to that set.
    /// </summary>
    [Fact]
    public async Task A_claim_comment_by_someone_who_cannot_push_does_not_make_an_executor_the_scripts()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", executor: "a-person", labelled: false);
        board.ClaimCommentBy(130, "stranger", "read", "a-person");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Field(130, "executor").ShouldBe("a-person");
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>#660, point 4: a claim comment by someone who can push still names an executor the janitor clears.</summary>
    [Fact]
    public async Task A_claim_comment_by_someone_who_can_push_makes_an_executor_the_scripts()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", executor: "claude-cloud/lane-frontend", labelled: false);
        board.ClaimCommentBy(130, "colleague", "write", "claude-cloud/lane-frontend");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Field(130, "executor").ShouldBeNull();
    }

    /// <summary>
    /// #668: a claim comment whose author has no permission record (GitHub answers 404, as for an app's <c>[bot]</c>) names
    /// no executor, and the issue is not left failed on every run until the comment is deleted.
    /// </summary>
    [Fact]
    public async Task A_claim_comment_by_an_author_without_a_permission_record_is_skipped()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", executor: "a-person", labelled: false);
        board.ClaimCommentBy(130, "some-app[bot]", null, "a-person");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Field(130, "executor").ShouldBe("a-person");
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>#668: any other failed permission read still leaves the issue to the next run, and the run fails.</summary>
    [Fact]
    public async Task A_permission_read_that_fails_leaves_the_issue_to_the_next_run()
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Todo", executor: "a-person", labelled: false);
        board.ClaimCommentBy(130, "colleague", "write", "a-person");
        board.Unavailable($"repos/{Repository}/collaborators/colleague/permission");

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        board.Field(130, "executor").ShouldBe("a-person");
    }

    /// <summary>
    /// #660, point 5: an executor is a value, whatever it reads. One named <c>keep</c> or <c>clear</c> is written as any
    /// other, never taken for the janitor's own instruction to keep or clear the field.
    /// </summary>
    [Theory]
    [InlineData("keep")]
    [InlineData("clear")]
    public async Task An_executor_named_like_an_instruction_is_written_as_a_value(string executor)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed", executor: string.Empty);
        await board.PushBranchAsync("agent/130", "chore(board): claim #130", Now - 600, executor);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Field(130, "executor").ShouldBe(executor);
    }

    /// <summary>
    /// GitHub did not start closed.sh for #570 and #635, which kept agent:ready and agent:claimed after they closed.
    /// The janitor's last pass finds such an issue through the search, one query per state label, and takes every
    /// board label off it once, however many queries list it; lane:* and context:* stay, for filtering.
    /// </summary>
    [Fact]
    public async Task A_closed_issue_the_search_lists_with_board_labels_loses_them_and_keeps_its_lane_and_context()
    {
        using var board = await Board.CreateAsync();
        board.NothingClaimed();
        board.Issue(570, "closed", "agent:ready", "agent:claimed", "needs:decision", "lane:backend", "context:billing");
        board.SearchLists("agent:ready", [570]);
        board.SearchLists("agent:claimed", [570]);
        board.SearchLists("needs:decision", [570]);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.Labels(570).ShouldBe(["lane:backend", "context:billing"]);
        board.Writes().ShouldBe(
            [
                $"DELETE repos/{Repository}/issues/570/labels/agent%3Aready ",
                $"DELETE repos/{Repository}/issues/570/labels/agent%3Aclaimed ",
                $"DELETE repos/{Repository}/issues/570/labels/needs%3Adecision ",
            ],
            ignoreOrder: true);
    }

    /// <summary>
    /// The search can list an issue someone reopened since it closed: the cleanup reads the issue again first, and an
    /// open issue keeps its labels, its state being what it was.
    /// </summary>
    [Fact]
    public async Task An_issue_the_search_lists_but_that_is_open_again_keeps_its_labels()
    {
        using var board = await Board.CreateAsync();
        board.NothingClaimed();
        board.Issue(635, "open", "agent:ready", "lane:backend");
        board.SearchLists("agent:ready", [635]);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldContain("#635 is open; its labels stay.");
        board.Labels(635).ShouldBe(["agent:ready", "lane:backend"]);
        board.Writes().ShouldBeEmpty();
    }

    /// <summary>
    /// A search that fails, or that GitHub answers as incomplete, may have left closed issues out: the run says so
    /// and exits 1, so the next run lists them again. It stops nothing else: the claims are reconciled, the other
    /// labels are searched, and the closed issues found are cleaned up.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_search_that_fails_or_comes_back_incomplete_fails_the_run_and_the_other_passes_still_run(bool incomplete)
    {
        using var board = await Board.CreateAsync();
        board.Claimed(130, "Claimed");
        board.Issue(570, "closed", "agent:ready", "needs:decision", "lane:backend");
        if (incomplete)
        {
            board.SearchLists("agent:ready", [570], incomplete: true);
        }
        else
        {
            board.SearchFails("agent:ready");
        }

        board.SearchLists("needs:decision", [570]);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(1, run.ToString());
        run.Error.ShouldContain("closed issues labelled agent:ready");
        board.Writes().ShouldContain($"DELETE repos/{Repository}/issues/130/labels/agent%3Aclaimed ");
        board.Labels(570).ShouldBe(["lane:backend"]);
    }

    /// <summary>
    /// The search answers at most 100 issues a page: a full page means there may be more, so the janitor reads the next
    /// page, and cleans up the issues it lists too.
    /// </summary>
    [Fact]
    public async Task A_full_page_of_closed_issues_leads_to_the_second_page_being_read()
    {
        using var board = await Board.CreateAsync();
        board.NothingClaimed();
        int[] first = [.. Enumerable.Range(1000, 100)];
        foreach (var number in first)
        {
            board.Issue(number, "closed", "agent:claimed", "lane:backend");
        }

        board.Issue(1100, "closed", "agent:claimed", "lane:backend");
        board.SearchLists("agent:claimed", first);
        board.SearchLists("agent:claimed", [1100], page: 2);

        var run = await board.JanitorAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        board.SearchReads().ShouldContain("agent:claimed 2");
        board.Labels(1100).ShouldBe(["lane:backend"]);
        board.Labels(1000).ShouldBe(["lane:backend"]);
    }

    /// <summary>
    /// A repository holding the board scripts, its bare <c>origin</c> with a <c>main</c> branch, and a stub <c>gh</c> that
    /// answers <c>gh api &lt;path&gt;</c> and <c>gh project ...</c> reads from files (404 where none, 500 for
    /// "unavailable"; the closed-issue search answers an empty result where none) and appends every write to a log, one
    /// line each.
    /// </summary>
    private sealed class Board : IDisposable
    {
        private readonly string root;
        private readonly string checkout;
        private readonly string answers;
        private readonly string log;
        private readonly bool project;
        private readonly Dictionary<int, JsonArray> claimComments = [];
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
        /// An open issue labelled <c>agent:claimed</c> unless told otherwise (and any further labels and an assignee),
        /// listed on the given page, with this Status and Executor on the board, and the claim comment <c>next.sh</c> wrote
        /// naming the stub's claim executor.
        /// </summary>
        public void Claimed(
            int number,
            string status,
            string? label = null,
            int page = 1,
            bool firstPageOfPullRequests = false,
            string executor = Executor,
            bool labelled = true,
            string? assignee = null)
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

            var assignees = new JsonArray();
            if (assignee is not null)
            {
                assignees.Add(new JsonObject { ["login"] = assignee });
            }

            var issue = new JsonObject { ["number"] = number, ["state"] = "open", ["labels"] = labels, ["assignees"] = assignees };
            Answer($"repos/{Repository}/issues/{number}", issue);

            JsonArray first = [];
            if (firstPageOfPullRequests)
            {
                // A full page of pull requests labelled agent:claimed (the issues list holds them too), none an issue.
                for (var pull = 1000; pull < 1100; pull++)
                {
                    var json = new JsonObject { ["number"] = pull, ["state"] = "open", ["labels"] = labels.DeepClone(), ["assignees"] = new JsonArray(), ["pull_request"] = new JsonObject() };
                    first.Add(json);
                }
            }

            JsonArray own = labelled ? [issue.DeepClone()] : [];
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
            if (executor.Length > 0)
            {
                item["executor"] = executor;
            }

            items.Add(item);
            Answer("project/items", new JsonObject { ["items"] = items.DeepClone() });
            claimComments[number] = [];
            ClaimCommentBy(number, Developer, "write", Executor);
        }

        /// <summary>
        /// A claim comment on the issue as next.sh posts it, by a person with the given permission on the repository; without
        /// one, the permission read answers 404, as GitHub does for a login it has no collaborator record of (an app's bot).
        /// </summary>
        public void ClaimCommentBy(
            int number,
            string login,
            string? permission,
            string executor)
        {
            var json = new JsonObject
            {
                ["body"] = $"<!-- board:claim -->\nClaimed by `{executor}` on branch `agent/{number}`.",
                ["user"] = new JsonObject { ["login"] = login },
            };
            claimComments[number].Add(json);
            Answer(
                $"repos/{Repository}/issues/{number}/comments?per_page=100&page=1",
                claimComments[number].DeepClone());
            if (permission is not null)
            {
                Answer(
                    $"repos/{Repository}/collaborators/{login}/permission",
                    new JsonObject { ["permission"] = permission });
            }
        }

        /// <summary>Puts the given number of items of other, closed issues in Done ahead of the issues claimed after it.</summary>
        public void ItemsBefore(int count)
        {
            for (var other = 0; other < count; other++)
            {
                var json = new JsonObject { ["id"] = $"item-other-{other}", ["content"] = new JsonObject { ["url"] = $"https://github.com/{Repository}/issues/{5000 + other}" }, ["status"] = "Done" };
                items.Add(json);
            }

            Answer("project/items", new JsonObject { ["items"] = items.DeepClone() });
        }

        /// <summary>The labels the issue holds now, after every write the stub applied.</summary>
        public string[] Labels(int number)
        {
            var issue = Path.Combine(answers, $"repos/{Repository}/issues/{number}.json");
            return [.. JsonNode.Parse(File.ReadAllText(issue))!["labels"]!.AsArray().Select(label => label!["name"]!.GetValue<string>())];
        }

        /// <summary>A board field of the issue's item now (<c>status</c> or <c>executor</c>), after every write the stub applied.</summary>
        public string? Field(
            int number,
            string name) =>
            JsonNode.Parse(File.ReadAllText(Path.Combine(answers, "project/items.json")))!["items"]!.AsArray()
                .Single(item => item!["id"]!.GetValue<string>() == $"item-{number}")![name]?.GetValue<string>();

        /// <summary>Forgets the writes logged so far, so a second run's are read alone.</summary>
        public void ForgetWrites() => File.WriteAllText(log, string.Empty);

        /// <summary>The repository's open pull requests, by head branch (any repository's, a fork's included).</summary>
        public void OpenPullRequests(params string[] heads)
        {
            pullRequests.Clear();
            var number = 400;
            foreach (var head in heads)
            {
                var json = new JsonObject { ["number"] = number++, ["state"] = "open", ["head"] = new JsonObject { ["ref"] = head } };
                pullRequests.Add(json);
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

        /// <summary>No issue labelled <c>agent:claimed</c> and nothing on the board, for tests of closed issues.</summary>
        public void NothingClaimed()
        {
            Answer(IssuesPage(1), new JsonArray());
            Answer("project/items", new JsonObject { ["items"] = items.DeepClone() });
        }

        /// <summary>An issue in this state (<c>closed</c> or <c>open</c>) holding these labels, as read.</summary>
        public void Issue(
            int number,
            string state,
            params string[] labels)
        {
            var names = new JsonArray([.. labels.Select(label => (JsonNode)new JsonObject { ["name"] = label })]);
            var answer = new JsonObject { ["number"] = number, ["state"] = state, ["labels"] = names, ["assignees"] = new JsonArray() };
            Answer($"repos/{Repository}/issues/{number}", answer);
        }

        /// <summary>
        /// The search for closed issues labelled <paramref name="label"/> lists these issues on this page, and says it
        /// is incomplete if told so. A page no test set answers an empty, complete result.
        /// </summary>
        public void SearchLists(
            string label,
            int[] numbers,
            int page = 1,
            bool incomplete = false)
        {
            var found = new JsonArray([.. numbers.Select(number => (JsonNode)new JsonObject { ["number"] = number })]);
            Answer(
                SearchPage(label, page),
                new JsonObject { ["total_count"] = numbers.Length, ["incomplete_results"] = incomplete, ["items"] = found });
        }

        /// <summary>Makes the search for closed issues labelled <paramref name="label"/> fail on this page (500).</summary>
        public void SearchFails(
            string label,
            int page = 1) =>
            Unavailable(SearchPage(label, page));

        /// <summary>Each closed-issue search page the janitor read, as "<c>&lt;label&gt; &lt;page&gt;</c>".</summary>
        public string[] SearchReads()
        {
            var reads = Path.Combine(answers, "search-reads");
            return File.Exists(reads) ? File.ReadAllLines(reads) : [];
        }

        /// <summary>Pushes a branch to <c>origin</c> whose last commit, on top of <c>main</c>, has this subject and time.</summary>
        public async Task PushBranchAsync(
            string branch,
            string subject,
            long time,
            string executor = Executor)
        {
            var commit = await CommitAsync(subject, time, executor: executor);
            await GitAsync("push", "--quiet", "origin", $"{commit}:refs/heads/{branch}");
            Answer(
                $"repos/{Repository}/pulls?state=open&head={Uri.EscapeDataString($"owner:{branch}")}",
                new JsonArray());
        }

        /// <summary>Answers the first pass's lookup of the branch's open pull requests with one, under review.</summary>
        public void PullRequestOpenFrom(
            string branch)
        {
            var json = new JsonObject { ["number"] = 500, ["state"] = "open", ["head"] = new JsonObject { ["ref"] = branch } };
            Answer(
                $"repos/{Repository}/pulls?state=open&head={Uri.EscapeDataString($"owner:{branch}")}",
                new JsonArray(json));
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

        /// <summary>Pushes a parked branch: a claim commit, then <c>release.sh</c>'s release commit on top, at this time.</summary>
        public async Task ParkedBranchAsync(
            string branch,
            int number,
            long time)
        {
            var claim = await CommitAsync($"chore(board): claim #{number}", time);
            var release = await CommitAsync($"chore(board): release #{number}", time, claim);
            await GitAsync("push", "--quiet", "origin", $"{release}:refs/heads/{branch}");
            Answer(
                $"repos/{Repository}/pulls?state=open&head={Uri.EscapeDataString($"owner:{branch}")}",
                new JsonArray());
        }

        /// <summary>Sets an issue's Status on the board the first time a board field is written, as a person would meanwhile.</summary>
        public void SetStatusOnFirstEdit(
            int number,
            string status) =>
            RunOnFirst(
                "on-edit",
                SetFields(number, status, executor: null));

        /// <summary>
        /// Pushes the issue's branch with a claim commit the first time a board field is written and records what
        /// <c>next.sh</c> writes for it (Claimed and its executor), before the janitor's own write lands.
        /// </summary>
        public async Task ClaimOnFirstEditAsync(
            string branch,
            int number)
        {
            var commit = await CommitAsync($"chore(board): claim #{number}", Now);
            RunOnFirst(
                "on-edit",
                $"git -C '{checkout}' push --quiet origin '{commit}:refs/heads/{branch}'\n{SetFields(number, "Claimed", Executor)}");
        }

        /// <summary>Pushes a release commit on top of the branch the first time a label is added, as a release racing the janitor would.</summary>
        public async Task ReleaseOnFirstLabelAsync(
            string branch,
            int number)
        {
            var head = await GitAsync("ls-remote", "origin", $"refs/heads/{branch}");
            var release = await CommitAsync($"chore(board): release #{number}", Now, head.Split('\t')[0]);
            RunOnFirst(
                "on-label",
                $"git -C '{checkout}' push --quiet origin '{release}:refs/heads/{branch}'");
        }

        /// <summary>Makes the board's field writes fail from the nth on (1 for every one), as GitHub's project API does on a server error.</summary>
        public void BoardWritesFailFrom(int nth) =>
            File.WriteAllText(
                Path.Combine(answers, "item-edit-fails-from"),
                nth.ToString(System.Globalization.CultureInfo.InvariantCulture));

        /// <summary>Makes the board's item reads fail from the nth on (1 for every one), as without <c>BOARD_TOKEN</c> or in an outage.</summary>
        public void BoardReadsFailFrom(int nth) =>
            File.WriteAllText(
                Path.Combine(answers, "item-list-fails-from"),
                nth.ToString(System.Globalization.CultureInfo.InvariantCulture));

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
                File.Delete(Path.Combine(answers, "item-edit-fails-from"));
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

        private static string SearchPage(
            string label,
            int page) =>
            $"search/issues?label={label.Replace(":", "%3A", StringComparison.Ordinal)}&page={page}";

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
            long time,
            string parent = "main",
            string executor = Executor)
        {
            var date = $"@{time} +0000";
            var start = new ProcessStartInfo("git")
            {
                WorkingDirectory = checkout,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            foreach (var argument in new[] { "commit-tree", "main^{tree}", "-p", parent, "-m", $"{subject}\n\nAgent-Executor: {executor}" })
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

        /// <summary>A shell line that sets the issue's item's Status, and its Executor unless null, on the board's answers.</summary>
        private string SetFields(
            int number,
            string status,
            string? executor)
        {
            var items = Path.Combine(answers, "project", "items.json");
            var executorSet = executor is null ? string.Empty : $" | .executor = \"{executor}\"";
            return $"jq '.items |= map(if .id == \"item-{number}\" then .status = \"{status}\"{executorSet} else . end)' '{items}' > '{items}.new' && mv '{items}.new' '{items}'";
        }

        /// <summary>Runs these shell lines the first time the stub reaches the hook (on-edit, on-delete, on-label), then never again.</summary>
        private void RunOnFirst(
            string hook,
            string lines)
        {
            var file = Path.Combine(answers, hook);
            File.WriteAllText(file, $"#!/usr/bin/env bash\nset -e\n{lines}\nrm -f '{file}'\n");
            MakeExecutable(file);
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
                # Reads answer from $GH_STUB_ANSWERS/<path>.json; writes are appended to $GH_STUB_LOG as "<METHOD> <path> <fields>",
                # then applied to the answers, so a later read sees them: labels on the issue and in the agent:claimed list,
                # Status and Executor on the board's item. A hook (on-delete, on-edit) runs after the log, before the write lands.
                set -euo pipefail
                update() {
                  local file="$1" filter="$2"
                  shift 2
                  [ -f "$file" ] || return 0
                  jq "$@" "$filter" "$file" > "$file.new" && mv "$file.new" "$file"
                }
                label_issue() {
                  local number="$1" label="$2" add="$3" issue="$GH_STUB_ANSWERS/repos/$GITHUB_REPOSITORY/issues/$1.json" page
                  if [ "$add" = true ]; then
                    update "$issue" 'if any(.labels[]; .name == $label) then . else .labels += [{name: $label}] end' --arg label "$label"
                  else
                    update "$issue" '.labels |= map(select(.name != $label))' --arg label "$label"
                  fi
                  [ "$label" = agent:claimed ] || return 0
                  for page in "$GH_STUB_ANSWERS/repos/$GITHUB_REPOSITORY/issues?state=open&labels=agent%3Aclaimed&per_page=100&page="*.json; do
                    [ -f "$page" ] || continue
                    update "$page" 'map(select(.number != $number))' --argjson number "$number"
                  done
                  if [ "$add" = true ] && [ -f "$issue" ]; then
                    page="$GH_STUB_ANSWERS/repos/$GITHUB_REPOSITORY/issues?state=open&labels=agent%3Aclaimed&per_page=100&page=1.json"
                    [ -f "$page" ] || echo '[]' > "$page"
                    update "$page" '. + [$issue[0]]' --slurpfile issue "$issue"
                  fi
                }
                edit_item() {
                  local id="" field="" option="" text="" clear=false items="$GH_STUB_ANSWERS/project/items.json"
                  while [ $# -gt 0 ]; do
                    case "$1" in
                      --id) id="$2"; shift 2 ;;
                      --field-id) field="$2"; shift 2 ;;
                      --single-select-option-id) option="$2"; shift 2 ;;
                      --text) text="$2"; shift 2 ;;
                      --clear) clear=true; shift ;;
                      *) shift ;;
                    esac
                  done
                  if [ -n "$option" ]; then
                    text="$(jq -r --arg field "$field" --arg option "$option" '.fields[] | select(.id == $field) | .options[] | select(.id == $option) | .name' "$GH_STUB_ANSWERS/project/fields.json")"
                  fi
                  if [ "$clear" = true ]; then
                    update "$items" '.items |= map(if .id == $id then del(.[$field]) else . end)' --arg id "$id" --arg field "$field"
                  else
                    update "$items" '.items |= map(if .id == $id then .[$field] = $value else . end)' --arg id "$id" --arg field "$field" --arg value "$text"
                  fi
                }
                answer() {
                  local file="$GH_STUB_ANSWERS/$1.json"
                  [ -f "$file" ] || { echo "gh: Not Found (HTTP 404): $1" >&2; exit 1; }
                  [ "$(cat "$file")" != unavailable ] || { echo "gh: Server Error (HTTP 500): $1" >&2; exit 1; }
                  cat "$file"
                }
                # GitHub's issue search, as the janitor asks it: one state label per query, closed issues of the
                # repository, page by page. Answers search/issues?label=<label>&page=<n> where a test set it, and an
                # empty result where not.
                search() {
                  local q="" per_page="" page="" label file
                  local pattern="^repo:${GITHUB_REPOSITORY}[ ]is:issue[ ]is:closed[ ]label:\"([^\"]+)\"$"
                  while [ $# -gt 0 ]; do
                    [ "$1" = -f ] || { echo "stub gh: search/issues does not take $1" >&2; exit 2; }
                    case "$2" in
                      q=*) q="${2#q=}" ;;
                      per_page=*) per_page="${2#per_page=}" ;;
                      page=*) page="${2#page=}" ;;
                      *) echo "stub gh: search/issues does not take $2" >&2; exit 2 ;;
                    esac
                    shift 2
                  done
                  if ! [[ "$q" =~ $pattern ]] || [ "$per_page" != 100 ] || [ -z "$page" ]; then
                    echo "gh: Validation Failed (HTTP 422): search/issues q=$q per_page=$per_page page=$page" >&2; exit 1
                  fi
                  label="${BASH_REMATCH[1]}"
                  echo "$label $page" >> "$GH_STUB_ANSWERS/search-reads"
                  file="search/issues?label=${label//:/%3A}&page=$page"
                  if [ -f "$GH_STUB_ANSWERS/$file.json" ]; then
                    answer "$file"
                  else
                    echo '{"total_count":0,"incomplete_results":false,"items":[]}'
                  fi
                }
                case "$1" in
                  api)
                    shift
                    method=GET
                    if [ "$1" = -X ]; then method="$2"; shift 2; fi
                    path="${1#/}"
                    shift
                    if [ "$method" = GET ] && [ "$path" = search/issues ]; then
                      search "$@"
                      exit 0
                    fi
                    if [ "$method" = GET ]; then
                      [ "${1:-}" != --paginate ] || { echo "stub gh: --paginate is not answered: $path" >&2; exit 2; }
                      answer "$path"
                      exit 0
                    fi
                    echo "$method $path $*" >> "$GH_STUB_LOG"
                    if [ "$method" = DELETE ] && [ -x "$GH_STUB_ANSWERS/on-delete" ]; then "$GH_STUB_ANSWERS/on-delete"; fi
                    if [ "$method" = POST ] && [ -x "$GH_STUB_ANSWERS/on-label" ] && [[ "$path" == */labels ]]; then "$GH_STUB_ANSWERS/on-label"; fi
                    if [[ "$path" =~ /issues/([0-9]+)/labels/(.+)$ ]] && [ "$method" = DELETE ]; then
                      label_issue "${BASH_REMATCH[1]}" "$(printf '%b' "${BASH_REMATCH[2]//%/\\x}")" false
                    elif [[ "$path" =~ /issues/([0-9]+)/labels$ ]] && [ "$method" = POST ] && [[ "${2:-}" == labels\[\]=* ]]; then
                      label_issue "${BASH_REMATCH[1]}" "${2#labels\[\]=}" true
                    fi
                    ;;
                  project)
                    case "$2" in
                      item-list)
                        count=$(( $(cat "$GH_STUB_ANSWERS/item-list-count" 2>/dev/null || echo 0) + 1 ))
                        echo "$count" > "$GH_STUB_ANSWERS/item-list-count"
                        if [ -f "$GH_STUB_ANSWERS/item-list-fails-from" ] && [ "$count" -ge "$(cat "$GH_STUB_ANSWERS/item-list-fails-from")" ]; then
                          echo "gh: Resource not accessible by integration (HTTP 403): item-list" >&2; exit 1
                        fi
                        # As gh does: at most --limit items (30 without it), and how many the board holds in all.
                        limit=30
                        while [ $# -gt 0 ]; do
                          if [ "$1" = --limit ]; then limit="$2"; fi
                          shift
                        done
                        answer project/items | jq --argjson limit "$limit" '{items: .items[:$limit], totalCount: (.items | length)}'
                        ;;
                      item-add)
                        # As GitHub does for an issue already on the board: the existing item.
                        url=""
                        while [ $# -gt 0 ]; do
                          if [ "$1" = --url ]; then url="$2"; fi
                          shift
                        done
                        echo "project item-add $url" >> "$GH_STUB_LOG"
                        answer project/items | jq -c --arg url "$url" '[.items[] | select(.content.url == $url)][0] // {id: "item-new"} | {id}'
                        ;;
                      field-list) answer project/fields ;;
                      view) echo '{"id":"project"}' ;;
                      item-edit)
                        shift 2
                        if [ -f "$GH_STUB_ANSWERS/item-edit-fails" ]; then echo "gh: Server Error (HTTP 502): item-edit" >&2; exit 1; fi
                        count=$(( $(cat "$GH_STUB_ANSWERS/item-edit-count" 2>/dev/null || echo 0) + 1 ))
                        echo "$count" > "$GH_STUB_ANSWERS/item-edit-count"
                        if [ -f "$GH_STUB_ANSWERS/item-edit-fails-from" ] && [ "$count" -ge "$(cat "$GH_STUB_ANSWERS/item-edit-fails-from")" ]; then
                          echo "gh: Server Error (HTTP 502): item-edit" >&2; exit 1
                        fi
                        echo "project item-edit $*" >> "$GH_STUB_LOG"
                        if [ -x "$GH_STUB_ANSWERS/on-edit" ]; then "$GH_STUB_ANSWERS/on-edit"; fi
                        edit_item "$@"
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

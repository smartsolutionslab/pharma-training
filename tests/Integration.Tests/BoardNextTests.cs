using System.Diagnostics;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/board/next.sh</c> hands out no issue that began to wait after it was listed: the claim reads the
/// issue again before it takes the branch and once more after, and a <c>## Waits on</c> or <c>## Depends on</c> section
/// found by either read counts. Each test copies the board scripts into a fresh repository with a bare <c>origin</c> and
/// answers <c>gh</c> with a stub whose reads of the issue are given one by one, the last one repeating.
/// </summary>
[Trait("Scope", "Platform")]
public sealed class BoardNextTests : IDisposable
{
    private const string WaitsOn = "Do it.\n\n## Waits on\n\nA release upstream.\n";
    private const string DependsOn = "Do it.\n\n## Depends on\n\n#7\n";
    private const string Free = "Do it.\n";

    private static readonly string GitHubFolder = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        "..",
        ".github"));

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    private readonly string root = Directory.CreateTempSubdirectory("board-next-").FullName;

    private string Checkout => Path.Combine(root, "checkout");

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task An_issue_that_waits_on_nothing_is_claimed()
    {
        await StartAsync(Free);

        var run = await NextAsync();

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.Trim().ShouldBe("130 agent/130");
        Writes().ShouldContain("issues/130/labels -f labels[]=agent:claimed");
    }

    [Theory]
    [InlineData(WaitsOn)]
    [InlineData(DependsOn)]
    public async Task An_issue_that_began_to_wait_after_it_was_listed_is_not_claimed(string body)
    {
        await StartAsync(body);

        var run = await NextAsync();

        run.ExitCode.ShouldBe(3, run.ToString());
        (await BranchSubjectAsync()).ShouldBeEmpty();
        Writes().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(WaitsOn)]
    [InlineData(DependsOn)]
    public async Task A_named_issue_that_began_to_wait_after_its_first_read_is_not_claimed(string body)
    {
        await StartAsync(Free, body);

        var run = await NextAsync("130");

        run.ExitCode.ShouldBe(1, run.ToString());
        (await BranchSubjectAsync()).ShouldBeEmpty();
        Writes().ShouldBeEmpty();
    }

    [Theory]
    [InlineData(WaitsOn)]
    [InlineData(DependsOn)]
    public async Task An_issue_that_began_to_wait_while_its_branch_was_taken_is_given_straight_back(string body)
    {
        await StartAsync(Free, body);

        var run = await NextAsync();

        run.ExitCode.ShouldBe(3, run.ToString());
        (await BranchSubjectAsync()).ShouldBe("chore(board): release #130");
        Writes().ShouldBeEmpty();
    }

    private static string Issue(
        int number,
        string body)
    {
        var payload = new
        {
            number,
            state = "open",
            body,
            labels = new[] { new { name = "agent:ready" }, new { name = "lane:backend" } },
            assignees = Array.Empty<object>(),
        };

        return JsonSerializer.Serialize(payload);
    }

    /// <summary>The repository and the stub: the listing shows an issue that waits on nothing, each later read the next body.</summary>
    private async Task StartAsync(params string[] bodies)
    {
        var origin = Path.Combine(root, "origin.git");
        await GitAsync(root, "init", "--quiet", "--bare", "--initial-branch=main", origin);
        await GitAsync(root, "init", "--quiet", "--initial-branch=main", Checkout);
        var board = Directory.CreateDirectory(Path.Combine(Checkout, ".github", "scripts", "board"));
        foreach (var script in Directory.GetFiles(Path.Combine(GitHubFolder, "scripts", "board")))
        {
            File.Copy(script, Path.Combine(board.FullName, Path.GetFileName(script)));
        }

        File.Copy(Path.Combine(GitHubFolder, "board.env"), Path.Combine(Checkout, ".github", "board.env"));
        await GitAsync(Checkout, "add", "--all");
        await GitAsync(Checkout, "commit", "--quiet", "--message", "chore: start");
        await GitAsync(Checkout, "remote", "add", "origin", origin);
        await GitAsync(Checkout, "push", "--quiet", "origin", "main");

        File.WriteAllText(Path.Combine(root, "listed.json"), $"[{Issue(130, Free)}]");
        File.WriteAllText(Path.Combine(root, "dependency.json"), Issue(7, Free));
        for (var read = 1; read <= bodies.Length; read++)
        {
            File.WriteAllText(Path.Combine(root, $"read-{read}.json"), Issue(130, bodies[read - 1]));
        }

        WriteStub();
    }

    private void WriteStub()
    {
        var bin = Directory.CreateDirectory(Path.Combine(root, "bin"));
        var gh = Path.Combine(bin.FullName, "gh");
        File.WriteAllText(gh, """
            #!/usr/bin/env bash
            # Answers next.sh's reads from $STUB; every write is appended to $STUB/writes.log.
            set -euo pipefail
            [ "$1" = api ] || { echo "stub gh: not answered: $*" >&2; exit 2; }
            shift
            if [ "$1" = -X ]; then
              echo "$2 ${*:3}" >> "$STUB/writes.log"
              exit 0
            fi
            case "$1" in
              repos/owner/repository/issues\?*) cat "$STUB/listed.json" ;;
              repos/owner/repository/issues/7) cat "$STUB/dependency.json" ;;
              repos/owner/repository/issues/130)
                read=$(( $(cat "$STUB/reads" 2>/dev/null || echo 0) + 1 ))
                echo "$read" > "$STUB/reads"
                while [ ! -f "$STUB/read-$read.json" ]; do read=$((read - 1)); done
                cat "$STUB/read-$read.json"
                ;;
              *) echo "stub gh: not answered: $*" >&2; exit 2 ;;
            esac
            """);
        // The scripts run under bash, so only a Unix runner reaches them; Windows has no execute bit to set.
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(gh, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private string Writes()
    {
        var log = Path.Combine(root, "writes.log");
        return File.Exists(log) ? File.ReadAllText(log) : string.Empty;
    }

    /// <summary>The subject of the issue's branch's last commit on the remote, or nothing without a branch.</summary>
    private async Task<string> BranchSubjectAsync() =>
        await GitAsync(
            Path.Combine(root, "origin.git"),
            "for-each-ref",
            "--format=%(subject)",
            "refs/heads/agent");

    private async Task<CommandRun> NextAsync(params string[] named) =>
        await RunAsync(
            "bash",
            Checkout,
            [".github/scripts/board/next.sh", "backend", "claude-cloud/lane-backend", .. named]);

    private async Task<string> GitAsync(
        string directory,
        params string[] arguments)
    {
        var run = await RunAsync("git", directory, arguments);
        run.ExitCode.ShouldBe(0, $"git {string.Join(' ', arguments)}: {run.Error}");
        return run.Output.Trim();
    }

    private async Task<CommandRun> RunAsync(
        string command,
        string directory,
        IReadOnlyList<string> arguments)
    {
        var start = new ProcessStartInfo(command)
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

        start.Environment["PATH"] = $"{Path.Combine(root, "bin")}{Path.PathSeparator}{Environment.GetEnvironmentVariable("PATH")}";
        start.Environment["STUB"] = root;
        start.Environment["GITHUB_REPOSITORY"] = "owner/repository";
        // A board named in the caller's environment must not be reached from here.
        start.Environment["BOARD_PROJECT_OWNER"] = string.Empty;
        start.Environment["BOARD_PROJECT_NUMBER"] = string.Empty;
        start.Environment["GIT_AUTHOR_NAME"] = "Board test";
        start.Environment["GIT_AUTHOR_EMAIL"] = "board@example.invalid";
        start.Environment["GIT_COMMITTER_NAME"] = "Board test";
        start.Environment["GIT_COMMITTER_EMAIL"] = "board@example.invalid";
        using var limit = new CancellationTokenSource(Timeout);
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{command} did not start.");
        var output = process.StandardOutput.ReadToEndAsync(limit.Token);
        var error = process.StandardError.ReadToEndAsync(limit.Token);
        await process.WaitForExitAsync(limit.Token);
        return new CommandRun(process.ExitCode, await output, await error);
    }
}

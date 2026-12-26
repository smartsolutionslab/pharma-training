using System.Diagnostics;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// <c>.github/scripts/check-deploy-environments.sh &lt;owner/repository&gt;</c>, which the runbook runs before the first
/// deploy and before real data (#278): both GitHub environments, <c>staging</c> and <c>production</c>, deploy from the
/// branch <c>main</c> and the tags <c>deploy/*</c> alone, so a <c>deploy.yml</c> changed on another branch gets neither
/// their secrets nor their Azure identity; and <c>production</c> waits for reviewers, never the one who started the run.
/// Neither lets an administrator bypass those rules, and a tag ruleset, active, keeps everyone off <c>deploy/*</c> tags
/// but its bypass list: whoever can create such a tag could otherwise point it at a <c>deploy.yml</c> of their own.
/// It reads the repository with <c>gh api</c>, here a stub that answers from files as GitHub's REST API would.
/// </summary>
[Trait("Scope", "Platform")]
public class DeployEnvironmentsCheckTests
{
    private const string Repository = "owner/repository";

    private static readonly string Script = Path.GetFullPath(Path.Combine(
        Path.GetDirectoryName(Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath)!,
        "..",
        ".github",
        "scripts",
        "check-deploy-environments.sh"));

    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task Environments_restricted_to_main_and_deploy_tags_pass()
    {
        var run = await CheckAsync(Restricted("staging", reviewers: false), Restricted("production", reviewers: true));

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task An_environment_that_any_branch_may_deploy_from_fails_naming_it()
    {
        var staging = Restricted("staging", reviewers: false);
        staging.Environment["deployment_branch_policy"] = null;

        var run = await CheckAsync(staging, Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("staging");
        run.Output.ShouldNotContain("production");
    }

    [Fact]
    public async Task An_environment_open_to_every_protected_branch_fails()
    {
        var production = Restricted("production", reviewers: true);
        production.Environment["deployment_branch_policy"] = new JsonObject { ["protected_branches"] = true, ["custom_branch_policies"] = false };

        var run = await CheckAsync(Restricted("staging", reviewers: false), production);

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("production");
    }

    [Theory]
    [InlineData("branch:main,tag:deploy/*,branch:feature/*")]
    [InlineData("branch:main,branch:deploy/*")]
    [InlineData("branch:main")]
    [InlineData("branch:*,tag:deploy/*")]
    public async Task Any_other_list_of_branches_and_tags_fails_naming_what_it_allows(string policies)
    {
        var staging = Restricted("staging", reviewers: false);
        staging.Policies = Policies(policies);

        var run = await CheckAsync(staging, Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("staging");
    }

    [Fact]
    public async Task Production_without_reviewers_fails()
    {
        var run = await CheckAsync(Restricted("staging", reviewers: false), Restricted("production", reviewers: false));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("production");
    }

    [Fact]
    public async Task Production_whose_reviewers_may_approve_their_own_run_fails()
    {
        var production = Restricted("production", reviewers: true);
        production.Environment["protection_rules"]!.AsArray()[0]!["prevent_self_review"] = false;

        var run = await CheckAsync(Restricted("staging", reviewers: false), production);

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("production");
    }

    [Fact]
    public async Task A_missing_environment_fails_naming_it()
    {
        var run = await CheckAsync(Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("staging");
    }

    [Theory]
    [InlineData("staging")]
    [InlineData("production")]
    public async Task An_environment_whose_rules_administrators_may_bypass_fails_naming_it(string name)
    {
        var staging = Restricted("staging", reviewers: false);
        var production = Restricted("production", reviewers: true);
        (name == "staging" ? staging : production).Environment["can_admins_bypass"] = true;

        var run = await CheckAsync(staging, production);

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain(name);
        run.Output.ShouldContain("bypass");
    }

    [Fact]
    public async Task Without_a_tag_ruleset_for_deploy_tags_the_check_fails()
    {
        var run = await CheckWithRulesetAsync(
            null,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("deploy/*");
    }

    [Theory]
    [InlineData("creation")]
    [InlineData("update")]
    [InlineData("deletion")]
    public async Task A_tag_ruleset_that_leaves_creating_moving_or_deleting_deploy_tags_open_fails(string rule)
    {
        var ruleset = DeployTagRuleset();
        var rules = ruleset["rules"]!.AsArray();
        rules.Remove(rules.Single(candidate => (string?)candidate!["type"] == rule));

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("deploy/*");
    }

    [Fact]
    public async Task A_tag_ruleset_that_is_only_evaluated_fails()
    {
        var ruleset = DeployTagRuleset();
        ruleset["enforcement"] = "evaluate";

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
    }

    [Theory]
    [InlineData("refs/tags/v*", "")]
    [InlineData("refs/tags/deploy/*", "refs/tags/deploy/hotfix")]
    public async Task A_tag_ruleset_that_misses_some_deploy_tags_fails(
        string include,
        string exclude)
    {
        var ruleset = DeployTagRuleset();
        ruleset["conditions"]!["ref_name"]!["include"] = new JsonArray(include);
        JsonArray excluded = [];
        if (exclude.Length > 0)
        {
            excluded.Add(exclude);
        }

        ruleset["conditions"]!["ref_name"]!["exclude"] = excluded;

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
    }

    [Fact]
    public async Task A_ruleset_on_all_tags_covers_deploy_tags()
    {
        var ruleset = DeployTagRuleset();
        ruleset["conditions"]!["ref_name"]!["include"] = new JsonArray("~ALL");

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task A_tag_ruleset_a_role_below_admin_may_bypass_fails(int role)
    {
        var ruleset = DeployTagRuleset();
        ruleset["bypass_actors"]!.AsArray().Add(new JsonObject { ["actor_id"] = role, ["actor_type"] = "RepositoryRole", ["bypass_mode"] = "always" });

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("deploy/*");
        run.Output.ShouldContain("bypass");
    }

    [Fact]
    public async Task The_check_prints_who_may_bypass_the_deploy_tags_for_a_person_to_confirm()
    {
        var ruleset = DeployTagRuleset();
        ruleset["bypass_actors"]!.AsArray().Add(new JsonObject { ["actor_id"] = 1234, ["actor_type"] = "Team", ["bypass_mode"] = "always" });

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldBe(0, run.ToString());
        run.Output.ShouldContain("Team 1234");
        run.Output.ShouldContain("RepositoryRole 5");
    }

    [Fact]
    public async Task Main_without_a_pull_request_rule_or_without_refusing_force_pushes_fails()
    {
        var staging = Restricted("staging", reviewers: false);
        var production = Restricted("production", reviewers: true);

        var withoutPullRequests = await CheckRepositoryAsync(
            DeployTagRuleset(),
            MainRules("non_fast_forward"),
            null,
            staging,
            production);
        var withForcePushes = await CheckRepositoryAsync(
            DeployTagRuleset(),
            MainRules("pull_request"),
            null,
            staging,
            production);
        var unprotected = await CheckRepositoryAsync(DeployTagRuleset(), MainRules(), null, staging, production);

        foreach (var run in new[] { withoutPullRequests, withForcePushes, unprotected })
        {
            run.ExitCode.ShouldNotBe(0, run.ToString());
            run.Output.ShouldContain("main:");
        }
    }

    /// <summary>
    /// The review of #335: GitHub shows a ruleset's bypass list only to whoever may administer it. A ruleset read without
    /// one is not a ruleset nobody may bypass: the check says it cannot tell, and fails.
    /// </summary>
    [Fact]
    public async Task A_tag_ruleset_read_without_its_bypass_list_fails_as_unreadable()
    {
        var ruleset = DeployTagRuleset();
        ruleset.Remove("bypass_actors");

        var run = await CheckWithRulesetAsync(
            ruleset,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("cannot read who may bypass");
        run.Output.ShouldNotContain("nobody");
    }

    [Fact]
    public async Task Main_whose_classic_protection_cannot_be_read_is_reported_as_unreadable_not_as_unprotected()
    {
        var run = await CheckRepositoryAsync(
            DeployTagRuleset(),
            MainRules(),
            new JsonObject { ["forbidden"] = true },
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("main:");
        run.Output.ShouldContain("HTTP 403");
    }

    [Fact]
    public async Task Main_whose_classic_protection_does_not_say_whether_it_allows_force_pushes_fails()
    {
        var protection = new JsonObject { ["required_pull_request_reviews"] = new JsonObject { ["required_approving_review_count"] = 1 } };

        var run = await CheckRepositoryAsync(
            DeployTagRuleset(),
            MainRules(),
            protection,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("force pushes");
    }

    [Fact]
    public async Task Main_protected_by_classic_branch_protection_passes()
    {
        var protection = new JsonObject
        {
            ["required_pull_request_reviews"] = new JsonObject { ["required_approving_review_count"] = 1 },
            ["allow_force_pushes"] = new JsonObject { ["enabled"] = false },
        };

        var run = await CheckRepositoryAsync(
            DeployTagRuleset(),
            MainRules(),
            protection,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldBe(0, run.ToString());
    }

    [Fact]
    public async Task Main_whose_classic_protection_allows_force_pushes_fails()
    {
        var protection = new JsonObject
        {
            ["required_pull_request_reviews"] = new JsonObject { ["required_approving_review_count"] = 1 },
            ["allow_force_pushes"] = new JsonObject { ["enabled"] = true },
        };

        var run = await CheckRepositoryAsync(
            DeployTagRuleset(),
            MainRules(),
            protection,
            Restricted("staging", reviewers: false),
            Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("main:");
    }

    /// <summary>The tag ruleset the README asks for: active on <c>refs/tags/deploy/*</c>, restricting creation, update and deletion.</summary>
    private static JsonObject DeployTagRuleset() => new()
    {
        ["id"] = 7,
        ["name"] = "deploy tags",
        ["target"] = "tag",
        ["enforcement"] = "active",
        ["conditions"] = new JsonObject
        {
            ["ref_name"] = new JsonObject { ["include"] = new JsonArray("refs/tags/deploy/*"), ["exclude"] = new JsonArray() },
        },
        ["rules"] = new JsonArray(
            new JsonObject { ["type"] = "creation" },
            new JsonObject { ["type"] = "update" },
            new JsonObject { ["type"] = "deletion" }),
        ["bypass_actors"] = new JsonArray(new JsonObject { ["actor_id"] = 5, ["actor_type"] = "RepositoryRole", ["bypass_mode"] = "always" }),
    };

    [Fact]
    public async Task An_environment_gh_cannot_read_is_reported_as_unreadable_not_as_missing()
    {
        var staging = Restricted("staging", reviewers: false);
        staging.Unreadable = true;

        var run = await CheckAsync(staging, Restricted("production", reviewers: true));

        run.ExitCode.ShouldNotBe(0, run.ToString());
        run.Output.ShouldContain("staging");
        run.Output.ShouldContain("HTTP 403");
        run.Output.ShouldNotContain("no such environment");
    }

    private static DeployEnvironment Restricted(
        string name,
        bool reviewers)
    {
        var rules = new JsonArray();
        if (reviewers)
        {
            var json = new JsonObject { ["type"] = "User", ["reviewer"] = new JsonObject { ["login"] = "owner" } };
            var otherJson = new JsonObject
            {
                ["type"] = "required_reviewers",
                ["prevent_self_review"] = true,
                ["reviewers"] = new JsonArray(json),
            };
            rules.Add(otherJson);
        }

        rules.Add(new JsonObject { ["type"] = "branch_policy" });
        var environment = new JsonObject
        {
            ["name"] = name,
            ["can_admins_bypass"] = false,
            ["protection_rules"] = rules,
            ["deployment_branch_policy"] = new JsonObject { ["protected_branches"] = false, ["custom_branch_policies"] = true },
        };
        return new DeployEnvironment(name, environment, Policies("branch:main,tag:deploy/*"));
    }

    private static JsonObject Policies(string list)
    {
        var policies = new JsonArray();
        foreach (var policy in list.Split(','))
        {
            var (type, name) = (policy[..policy.IndexOf(
                ':',
                StringComparison.Ordinal)], policy[(policy.IndexOf(':', StringComparison.Ordinal) + 1)..]);
            policies.Add(new JsonObject { ["name"] = name, ["type"] = type });
        }

        return new JsonObject { ["total_count"] = policies.Count, ["branch_policies"] = policies };
    }

    private static Task<CommandRun> CheckAsync(params DeployEnvironment[] environments) => CheckWithRulesetAsync(
        DeployTagRuleset(),
        environments);

    private static Task<CommandRun> CheckWithRulesetAsync(
        JsonObject? tagRuleset,
        params DeployEnvironment[] environments) =>
        CheckRepositoryAsync(tagRuleset, MainRules("pull_request", "non_fast_forward"), null, environments);

    /// <summary>What GitHub answers for the rules that apply to <c>main</c> (<c>GET /repos/{repo}/rules/branches/main</c>): these rule types.</summary>
    private static JsonArray MainRules(params string[] types)
    {
        JsonArray rules = [];
        foreach (var type in types)
        {
            rules.Add(new JsonObject { ["type"] = type, ["ruleset_source_type"] = "Repository", ["ruleset_id"] = 9 });
        }

        return rules;
    }

    /// <summary>
    /// Runs the script against a stub <c>gh</c> that answers <c>gh api &lt;path&gt;</c> from the environments and the tag
    /// ruleset given (none without one), and 404 otherwise.
    /// </summary>
    /// <param name="mainProtection">The classic branch protection of <c>main</c>, or null where it has none (404).</param>
    private static async Task<CommandRun> CheckRepositoryAsync(
        JsonObject? tagRuleset,
        JsonArray mainRules,
        JsonObject? mainProtection,
        params DeployEnvironment[] environments)
    {
        var directory = Directory.CreateTempSubdirectory("deploy-environments-");
        try
        {
            var answers = Directory.CreateDirectory(Path.Combine(directory.FullName, "answers"));
            foreach (var environment in environments)
            {
                var path = Path.Combine(answers.FullName, "repos", Repository, "environments", environment.Name);
                Directory.CreateDirectory(path);
                await File.WriteAllTextAsync(
                    path + ".json",
                    environment.Unreadable ? "forbidden" : environment.Environment.ToJsonString());
                await File.WriteAllTextAsync(
                    Path.Combine(path, "deployment-branch-policies.json"),
                    environment.Policies.ToJsonString());
            }

            var rulesets = Directory.CreateDirectory(Path.Combine(answers.FullName, "repos", Repository, "rulesets"));
            var listed = new JsonArray();
            if (tagRuleset is not null)
            {
                listed.Add(new JsonObject { ["id"] = tagRuleset["id"]!.DeepClone(), ["name"] = tagRuleset["name"]!.DeepClone(), ["target"] = "tag", ["enforcement"] = tagRuleset["enforcement"]!.DeepClone() });
                await File.WriteAllTextAsync(
                    Path.Combine(rulesets.FullName, $"{tagRuleset["id"]}.json"),
                    tagRuleset.ToJsonString());
            }

            await File.WriteAllTextAsync(rulesets.FullName + ".json", listed.ToJsonString());

            var mainRulesPath = Directory.CreateDirectory(Path.Combine(
                answers.FullName,
                "repos",
                Repository,
                "rules",
                "branches"));
            await File.WriteAllTextAsync(Path.Combine(mainRulesPath.FullName, "main.json"), mainRules.ToJsonString());
            if (mainProtection is not null)
            {
                var protection = Directory.CreateDirectory(Path.Combine(
                    answers.FullName,
                    "repos",
                    Repository,
                    "branches",
                    "main"));
                await File.WriteAllTextAsync(
                    Path.Combine(protection.FullName, "protection.json"),
                    mainProtection.ContainsKey("forbidden") ? "forbidden" : mainProtection.ToJsonString());
            }

            var bin = Directory.CreateDirectory(Path.Combine(directory.FullName, "bin"));
            var gh = Path.Combine(bin.FullName, "gh");
            await File.WriteAllTextAsync(gh, """
                #!/usr/bin/env bash
                [ "$1" = api ] || { echo "stub gh: only 'gh api [--paginate] <path>' is answered, not: $*" >&2; exit 2; }
                shift
                [ "$1" != --paginate ] || shift
                file="$GH_STUB_ANSWERS/${1#/}.json"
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
            };
            start.ArgumentList.Add(Script);
            start.ArgumentList.Add(Repository);
            start.Environment["PATH"] = $"{bin.FullName}:{Environment.GetEnvironmentVariable("PATH")}";
            start.Environment["GH_STUB_ANSWERS"] = answers.FullName;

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

    private sealed class DeployEnvironment(
        string name,
        JsonObject environment,
        JsonObject policies)
    {
        public string Name { get; } = name;

        public JsonObject Environment { get; } = environment;

        public JsonObject Policies { get; set; } = policies;

        /// <summary>Whether <c>gh api</c> refuses to read the environment (HTTP 403), as for a token without access.</summary>
        public bool Unreadable { get; set; }
    }
}

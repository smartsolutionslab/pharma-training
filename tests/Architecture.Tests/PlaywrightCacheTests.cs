using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// ci.yml's e2e job keeps Playwright's Chromium and the .deb files of its system libraries in the Actions cache (#904):
/// a download that stalls costs the run minutes, so only a new runner image or Playwright version makes one.
/// </summary>
public class PlaywrightCacheTests
{
    private const string CacheAction = "actions/cache@";

    private const string Install = "pnpm exec playwright install --with-deps chromium";

    private const string Browser = "~/.cache/ms-playwright";

    private const string Packages = "~/.cache/playwright-debs";

    private const string Archives = "/var/cache/apt/archives";

    [Fact]
    public async Task The_cache_key_is_the_runner_image_and_the_installed_Playwright_version()
    {
        var steps = Steps();
        var cache = Cache(steps);

        var (exitCode, output, outputs) = await RunKeyStepAsync(KeyStep(steps), "9.8.7");

        exitCode.ShouldBe(0, output);
        outputs.ShouldBe(["cache-key=playwright-chromium-ubuntu24-20261220.1.0-9.8.7"]);
        var id = Workflows.Scalar(KeyStep(steps), "id").ShouldNotBeNull();
        Workflows.Scalar(Workflows.Value(cache, "with"), "key").ShouldBe("${{ steps." + id + ".outputs.cache-key }}");
    }

    [Fact]
    public async Task Without_an_installed_Playwright_the_job_fails_before_it_asks_the_cache()
    {
        var (exitCode, output, outputs) = await RunKeyStepAsync(KeyStep(Steps()), version: null);

        exitCode.ShouldNotBe(0, output);
        output.ShouldContain("@playwright/test");
        outputs.ShouldBeEmpty();
    }

    [Fact]
    public void A_cold_cache_is_filled_after_the_installation_and_a_hit_hands_apt_its_packages_before_it()
    {
        var steps = Steps();
        var cache = Cache(steps);
        var hit = "steps." + Workflows.Scalar(cache, "id").ShouldNotBeNull() + ".outputs.cache-hit";

        var paths = Workflows.Scalar(Workflows.Value(cache, "with"), "path").ShouldNotBeNull();
        var after = steps
            .SkipWhile(step => step != cache)
            .Skip(1)
            .TakeWhile(step => Workflows.Scalar(step, "name") != "End-to-end tests")
            .ToList();

        paths.Split('\n', StringSplitOptions.RemoveEmptyEntries).ShouldBe([Browser, Packages]);
        after.Select(step => Workflows.Scalar(step, "if")).ShouldBe([$"{hit} == 'true'", null, $"{hit} != 'true'"]);
        var scripts = after.Select(step => Workflows.Scalar(step, "run").ShouldNotBeNull()).ToList();
        scripts[0].ShouldContain($"find {Packages} ");
        scripts[0].ShouldContain($"sudo cp -t {Archives} ");
        scripts[1].ShouldBe(Install);
        scripts[2].ShouldContain($"find {Archives} ");
        scripts[2].ShouldContain($"cp -t {Packages} ");
    }

    private static List<YamlNode> Steps()
    {
        var (workflow, problem) = Workflows.Load("ci.yml");
        workflow.ShouldNotBeNull(problem);
        return [.. Workflows.Steps(Workflows.Jobs(workflow).Single(job => job.Id == "e2e").Job)];
    }

    private static YamlNode Cache(List<YamlNode> steps) =>
        steps
            .Where(step => Workflows.Scalar(step, "uses")?.StartsWith(CacheAction, StringComparison.Ordinal) == true)
            .ShouldHaveSingleItem("ci.yml's e2e has no step that keeps Playwright's browser in the cache");

    /// <summary>The step before the cache, which works out its key.</summary>
    private static YamlNode KeyStep(List<YamlNode> steps) => steps[steps.IndexOf(Cache(steps)) - 1];

    /// <summary>Runs the step on a runner of a known image, beside a Playwright of this version or none.</summary>
    private static async Task<(int ExitCode, string Output, string[] Outputs)> RunKeyStepAsync(
        YamlNode step,
        string? version)
    {
        var root = Directory.CreateTempSubdirectory("playwright-cache-").FullName;
        try
        {
            var directory = Path.Combine(root, Workflows.Scalar(step, "working-directory").ShouldNotBeNull());
            Directory.CreateDirectory(directory);
            if (version is not null)
            {
                var package = Path.Combine(directory, "node_modules", "@playwright", "test");
                Directory.CreateDirectory(package);
                var manifest = Path.Combine(package, "package.json");
                await File.WriteAllTextAsync(manifest, $$"""{ "version": "{{version}}" }""");
            }

            var outputs = Path.Combine(root, "output");
            await File.WriteAllTextAsync(outputs, string.Empty);
            Dictionary<string, string> environment = new(StringComparer.Ordinal)
            {
                ["GITHUB_OUTPUT"] = outputs,
                ["ImageOS"] = "ubuntu24",
                ["ImageVersion"] = "20261220.1.0",
            };
            var script = Workflows.Scalar(step, "run").ShouldNotBeNull();

            var (exitCode, output) = await WorkflowSteps.RunBashAsync(directory, script, environment);

            return (exitCode, output, await File.ReadAllLinesAsync(outputs));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}

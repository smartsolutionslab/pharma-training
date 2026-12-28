using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// On a pull request, ci.yml's frontend and e2e run only when the change reaches them, and e2e runs only the end-to-end
/// tests it reaches (#786, docs/adr/0068). These tests read the two jobs' conditions and run their own steps.
/// </summary>
public class WebChecksFollowTheScopeTests
{
    private const string Learning = "web/app/e2e/learning.spec.ts";

    private const string Shell = "web/app/e2e/shell.spec.ts";

    /// <summary>
    /// frontend is skipped only when changes said <c>false</c>: a changes that failed says nothing, and frontend runs.
    /// A skipped check counts as passed.
    /// </summary>
    [Fact]
    public void Frontend_is_skipped_only_when_the_scope_says_the_web_app_is_not_reached()
    {
        var frontend = Job("frontend");

        Needs(frontend).ShouldBe(["changes", "web-image"], ignoreOrder: true);
        Workflows.Scalar(frontend, "if").ShouldBe("${{ always() && needs.changes.outputs.web != 'false' }}");
    }

    /// <summary>web-image is skipped when changes failed, so frontend's first step fails then too.</summary>
    [Theory]
    [InlineData("success", true)]
    [InlineData("failure", false)]
    [InlineData("cancelled", false)]
    [InlineData("skipped", false)]
    public async Task Frontend_fails_unless_the_web_image_was_built(
        string webImage,
        bool passes)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal) { ["needs.web-image.result"] = webImage };

        var (exitCode, output) = await StepAsync("frontend", "The web image built", values);

        Needs(Job("web-image")).ShouldBe(["changes"]);
        Workflows.Scalar(Job("web-image"), "if").ShouldBeNull();
        (exitCode == 0).ShouldBe(passes, output);
    }

    [Fact]
    public void The_end_to_end_tests_run_only_when_the_change_reaches_them()
    {
        var job = Job("e2e");

        Needs(job).ShouldBe(["changes"]);
        Workflows.Scalar(job, "if").ShouldBe("needs.changes.outputs.e2e == 'true'");
    }

    /// <summary>
    /// The step hands Playwright the tags of the modules in scope and the listed specs. Everything runs in a full run,
    /// when every spec is listed (a change to the shell), and when nothing says which.
    /// </summary>
    [Theory]
    [InlineData("partial", """["Learning"]""", "[]", """--pass-with-no-tests --grep @-?Learning(?![\w-])""")]
    [InlineData("partial", "[]", $"""["{Learning}"]""", """--pass-with-no-tests --grep  learning\.spec\.ts """)]
    [InlineData("partial", """["Learning"]""", $"""["{Shell}"]""", """--pass-with-no-tests --grep @-?Learning(?![\w-])| shell\.spec\.ts """)]
    [InlineData("partial", """["Learning"]""", $"""["{Learning}","{Shell}"]""", "")]
    [InlineData("partial", "[]", "[]", "")]
    [InlineData("full", """["Learning"]""", "[]", "")]
    public async Task The_end_to_end_tests_are_those_the_change_reaches(
        string scope,
        string modules,
        string specs,
        string expected)
    {
        Dictionary<string, string> values = new(StringComparer.Ordinal)
        {
            ["needs.changes.outputs.scope"] = scope,
            ["needs.changes.outputs.modules"] = modules,
            ["needs.changes.outputs.e2e-specs"] = specs,
        };

        var (exitCode, output) = await StepAsync("e2e", "End-to-end tests", values);

        exitCode.ShouldBe(0, output);
        output.TrimEnd('\n').ShouldBe(expected);
    }

    private static YamlNode Job(string id)
    {
        var (workflow, problem) = Workflows.Load("ci.yml");
        workflow.ShouldNotBeNull(problem);
        return Workflows.Jobs(workflow).Single(job => job.Id == id).Job;
    }

    private static List<string> Needs(YamlNode job) => Workflows.Value(job, "needs") switch
    {
        YamlSequenceNode several => [.. several.Children.Select(need => ((YamlScalarNode)need).Value!)],
        YamlScalarNode one => [one.Value!],
        _ => [],
    };

    /// <summary>Runs a job's step beside two specs and an e2e.sh that prints the arguments it is given.</summary>
    private static async Task<(int ExitCode, string Output)> StepAsync(
        string job,
        string name,
        Dictionary<string, string> values)
    {
        var step = Workflows.Steps(Job(job)).SingleOrDefault(candidate => Workflows.Scalar(candidate, "name") == name);
        step.ShouldNotBeNull($"ci.yml's {job} has no step named {name}");

        var directory = Directory.CreateTempSubdirectory("web-checks-").FullName;
        try
        {
            foreach (var file in (string[])[Learning, Shell, ".github/scripts/e2e.sh"])
            {
                var path = Path.Combine(directory, file);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllTextAsync(path, """echo "$*" """);
            }

            return await WorkflowSteps.RunBashAsync(
                directory,
                Workflows.Scalar(step, "run")!,
                WorkflowSteps.Filled(step, values));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

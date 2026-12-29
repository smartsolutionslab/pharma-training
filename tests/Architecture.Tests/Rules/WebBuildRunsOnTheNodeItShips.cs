using System.Globalization;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// The web app users get is built by <c>web/Dockerfile</c>, which the AppHost builds only in publish mode, so no test ran
/// on its Node version until CI does (#565): #328 showed green although its image could not be built, Node 26 shipping
/// no corepack. CI sets up the Node major version the Dockerfile builds with, and builds the image itself, in a job
/// <c>frontend</c> waits for, so a broken image fails a check the board watches (#568).
/// </summary>
public sealed partial class WebBuildRunsOnTheNodeItShips : IArchitectureRule
{
    private const string Dockerfile = "web/Dockerfile";

    public string Description => "Every workflow sets up the Node major version web/Dockerfile builds with, and a workflow builds web/Dockerfile in a job its frontend job needs.";

    public RuleScope Scope(ArchitectureModel model) =>
        WorkflowScope.All.And(RuleScope.Of(
            Dockerfile,
            new[] { Dockerfile }.Where(path => File.Exists(Path.Combine(model.Root, path)))));

    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/planted.yml",
        """
        on: push
        jobs:
          frontend:
            steps:
              - uses: actions/setup-node@v4
                with: { node-version: 22 }
        """).With(
        "web/Dockerfile",
        """
        FROM node:26-alpine
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var root = model.Root;
        var dockerfile = Path.Combine(root, Dockerfile);
        var workflows = Path.Combine(root, ".github", "workflows");
        if (!File.Exists(dockerfile) || !Directory.Exists(workflows)) return [];

        var shipped = NodeImage().Match(File.ReadAllText(dockerfile));
        if (!shipped.Success) return [$"{Dockerfile} builds from no node image (FROM node:<major>...)."];

        var major = shipped.Groups["major"].Value;
        List<string> violations = [];
        var builds = false;
        var watched = false;
        foreach (var path in Directory.EnumerateFiles(workflows)
            .Where(path => path.EndsWith(".yml", StringComparison.Ordinal) || path.EndsWith(
                ".yaml",
                StringComparison.Ordinal))
            .Order(StringComparer.Ordinal))
        {
            var file = Path.GetRelativePath(root, path).Replace('\\', '/');
            var stream = new YamlStream();
            try
            {
                using var reader = new StreamReader(path);
                stream.Load(reader);
            }
            catch (YamlException)
            {
                // WorkflowActionsArePinned names a file that is not valid YAML.
                continue;
            }

            foreach (var document in stream.Documents)
            {
                var frontend = Value(Value(document.RootNode, "jobs"), "frontend");
                var frontendNeeds = Needs(frontend);
                foreach (var (job, buildsImage) in ImageJobs(document.RootNode))
                {
                    if (!buildsImage || !frontendNeeds.Contains(job)) continue;

                    // A job whose need failed is skipped, and a skipped required check counts as passed: frontend runs
                    // always and fails itself on the image job's result, as backend does on its own needs.
                    if (Scalar(frontend, "if") is { } condition && condition.Contains(
                        "always()",
                        StringComparison.Ordinal) && ChecksResultOf(frontend, job))
                    {
                        watched = true;
                    }
                    else
                    {
                        violations.Add($"{file}: frontend needs {job}, but a failed {job} skips frontend, and a skipped required check counts as passed. Give frontend `if: ${{{{ always() }}}}` and a first step that fails unless needs.{job}.result is success, as backend does.");
                        watched = true;
                    }
                }
            }

            foreach (var step in stream.Documents.SelectMany(document => Steps(document.RootNode)))
            {
                if (Scalar(step, "uses") is { } uses && uses.StartsWith(
                    "actions/setup-node@",
                    StringComparison.Ordinal))
                {
                    var version = Scalar(Value(step, "with"), "node-version");
                    var configured = version is null ? null : LeadingMajor().Match(version);
                    if (configured is not { Success: true } || configured.Value != major)
                    {
                        violations.Add($"{file}:{step.Start.Line.ToString(CultureInfo.InvariantCulture)}: sets up Node {version ?? "(no node-version)"}, but {Dockerfile} builds with Node {major}.");
                    }
                }

                if (Scalar(step, "run") is { } run && DockerBuild().IsMatch(run) && run.Contains(
                    Dockerfile,
                    StringComparison.Ordinal))
                {
                    builds = true;
                }
            }
        }

        if (!builds)
        {
            violations.Add($"No workflow step builds {Dockerfile} (docker build --file {Dockerfile} ...), so a base image that cannot build it passes CI.");
        }
        else if (!watched)
        {
            violations.Add($"The job that builds {Dockerfile} is not among its workflow's frontend job's needs, so a broken image fails no check the board watches.");
        }

        return violations;
    }

    /// <summary>Every <c>jobs.&lt;job&gt;.steps[*]</c> mapping.</summary>
    private static IEnumerable<YamlMappingNode> Steps(YamlNode workflow) =>
        from job in Value(
            workflow,
            "jobs") is YamlMappingNode jobs ? jobs.Children.Values : Enumerable.Empty<YamlNode>()
        from step in Value(job, "steps") is YamlSequenceNode steps ? steps.Children : Enumerable.Empty<YamlNode>()
        where step is YamlMappingNode
        select (YamlMappingNode)step;

    /// <summary>Every job of the workflow, and whether one of its steps builds <see cref="Dockerfile"/>.</summary>
    private static IEnumerable<(string Job, bool BuildsImage)> ImageJobs(YamlNode workflow) =>
        from job in Value(
            workflow,
            "jobs") is YamlMappingNode jobs ? jobs.Children : Enumerable.Empty<KeyValuePair<YamlNode, YamlNode>>()
        let name = job.Key is YamlScalarNode { Value: { } value } ? value : string.Empty
        let steps = Value(
            job.Value,
            "steps") is YamlSequenceNode sequence ? sequence.Children.OfType<YamlMappingNode>() : []
        select (name, steps.Any(step => Scalar(step, "run") is { } run && DockerBuild().IsMatch(run) && run.Contains(
            Dockerfile,
            StringComparison.Ordinal)));

    /// <summary>Whether a step of the job reads <c>needs.&lt;need&gt;.result</c>, in its <c>env</c> or its <c>run</c>.</summary>
    private static bool ChecksResultOf(
        YamlNode? job,
        string need)
    {
        var result = $"needs.{need}.result";
        return JobSteps(job).Any(step =>
            Scalar(step, "run")?.Contains(result, StringComparison.Ordinal) == true
            || (Value(step, "env") is YamlMappingNode env
                && env.Children.Values.OfType<YamlScalarNode>().Any(entry => entry.Value?.Contains(
                    result,
                    StringComparison.Ordinal) == true)));
    }

    /// <summary>The steps of one job.</summary>
    private static IEnumerable<YamlMappingNode> JobSteps(YamlNode? job) =>
        Value(job, "steps") is YamlSequenceNode steps ? steps.Children.OfType<YamlMappingNode>() : [];

    /// <summary>A job's <c>needs</c>, given as one name or a list.</summary>
    private static HashSet<string> Needs(YamlNode? job) => Value(job, "needs") switch
    {
        YamlScalarNode { Value: { } one } => [with(StringComparer.Ordinal), one],
        YamlSequenceNode many => [with(StringComparer.Ordinal), .. many.Children.OfType<YamlScalarNode>().Select(need => need.Value ?? string.Empty)],
        _ => [with(StringComparer.Ordinal)],
    };

    private static YamlNode? Value(
        YamlNode? node,
        string key) =>
        node is YamlMappingNode mapping && mapping.Children.TryGetValue(
            new YamlScalarNode(key),
            out var value) ? value : null;

    private static string? Scalar(
        YamlNode? node,
        string key) => Value(node, key) is YamlScalarNode { Value: { } value } ? value : null;

    [GeneratedRegex(@"^FROM\s+(?:--platform=\S+\s+)?node:(?<major>\d+)", RegexOptions.Multiline)]
    private static partial Regex NodeImage();

    [GeneratedRegex(@"^\d+")]
    private static partial Regex LeadingMajor();

    [GeneratedRegex(@"\bdocker\s+(?:buildx\s+)?build\b")]
    private static partial Regex DockerBuild();
}

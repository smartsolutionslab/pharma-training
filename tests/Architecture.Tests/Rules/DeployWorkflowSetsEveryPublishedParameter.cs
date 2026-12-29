using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// <c>publish.yml</c> sets a placeholder for every parameter the AppHost declares without a default, so it is the list
/// of what a deployment must set. Each job of <c>deploy.yml</c> that deploys an environment sets every parameter
/// publish.yml sets for that environment, by name in an <c>env</c> or by a script that writes it, so the two workflows
/// cannot drift and no list is kept here.
/// <para>
/// One publish job publishes both environments (#783), and each <c>aspire publish</c> in a step's script names the
/// environment it publishes: <c>-e production</c> or <c>--environment=production</c>, quoted or not, on one line or
/// over lines continued with <c>\</c>; a line whose first non-blank character is <c>#</c> is a comment and publishes
/// nothing. What one environment declares alone (staging's Mailpit, production's relay, #130) sits in the <c>env</c>
/// of the steps that publish that environment, and only that environment's deploying job must set it. Everything else
/// publish.yml sets is required of every deploying job: the workflow's and every job's <c>env</c>, the <c>env</c> of
/// every step that publishes no environment, whatever its <c>if:</c>, and every parameter any script names, since a
/// script may write it to <c>$GITHUB_ENV</c>, which every later step reads. So a placeholder is never written there;
/// a publish whose environment this rule cannot read (a matrix's, a variable's, or none, which the CLI takes as
/// Production) is refused rather than guessed; and publish.yml publishes exactly the environments deploy.yml deploys,
/// no fewer and no more.
/// </para>
/// <para>
/// A parameter deploy.yml sets by name comes from the environment's secret or variable of the same name in upper snake
/// case (<c>Parameters__postgres-password</c> from <c>secrets.POSTGRES_PASSWORD</c>), and none names a module: a
/// per-module parameter is found from the service hosts, as the AppHost finds them.
/// </para>
/// </summary>
public sealed partial class DeployWorkflowSetsEveryPublishedParameter : IArchitectureRule
{
    private const string Prefix = "Parameters__";

    public string Description => "publish.yml publishes, each by name, the environments deploy.yml deploys; each deploying job sets every Parameters__* publish.yml sets for its environment, from the secret or variable of the same name, and names no module.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.Of("publish.yml", "deploy.yml");

    public RuleProbe Probe => RuleProbe.Planting(
        ".github/workflows/publish.yml",
        """
        jobs:
          publish:
            steps:
              - run: aspire publish -e staging
                env:
                  Parameters__planted-password: placeholder
        """).With(
        ".github/workflows/deploy.yml",
        """
        jobs:
          staging:
            environment: staging
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var (publish, publishProblem) = Workflows.Load(model, "publish.yml");
        if (publish is null) return [publishProblem!];

        var (deploy, deployProblem) = Workflows.Load(model, "deploy.yml");
        if (deploy is null)
        {
            return [$"{deployProblem} It deploys staging and production and must set every parameter publish.yml sets."];
        }

        return Violations(publish, deploy, ModuleNames(model.Root));
    }

    /// <summary>
    /// The violations of <paramref name="publish"/> and <paramref name="deploy"/>, each a workflow's root mapping, where
    /// <paramref name="modules"/> are the names no deploy.yml parameter may hold.
    /// </summary>
    public static IEnumerable<string> Violations(
        YamlNode publish,
        YamlNode deploy,
        IReadOnlyCollection<string> modules)
    {
        Ensure.That(publish).IsNotNull();
        Ensure.That(deploy).IsNotNull();
        Ensure.That(modules).IsNotNull();

        var jobs = Workflows.Jobs(deploy).Where(job => Workflows.Value(job.Job, "environment") is not null).ToList();
        if (jobs.Count == 0) return ["deploy.yml has no job with an environment."];

        List<PublishStep> steps = [.. Workflows.Jobs(publish).SelectMany(job => Workflows.Steps(job.Job).Select(
            (step, index) => PublishStep.Read(job.Id, step, index)))];
        List<string> deployed = [.. jobs
            .Select(job => Workflows.Scalar(job.Job, "environment") ?? string.Empty)
            .Distinct(StringComparer.Ordinal)];
        List<string> published = [.. steps.SelectMany(step => step.Environments).Distinct(StringComparer.Ordinal)];

        List<string> violations = [];
        foreach (var (id, job) in jobs)
        {
            var environment = Workflows.Scalar(job, "environment") ?? string.Empty;
            var required = RequiredFor(publish, steps, environment).ToHashSet(StringComparer.Ordinal);
            var set = ParametersSet(deploy, job).ToHashSet(StringComparer.Ordinal);
            violations.AddRange(required
                .Where(parameter => !set.Contains(parameter))
                .Order(StringComparer.Ordinal)
                .Select(parameter => $"deploy.yml job '{id}' does not set {parameter}, which publish.yml sets for {environment}."));
        }

        violations.AddRange(EnvSources(deploy)
            .Where(entry => entry.Name.StartsWith(Prefix, StringComparison.Ordinal))
            .Where(entry => !FromItsOwnName(entry.Name, entry.Value))
            .Select(entry => $"deploy.yml sets {entry.Name} to '{entry.Value}'; it comes from ${{{{ secrets.{Conventional(entry.Name)} }}}} or ${{{{ vars.{Conventional(entry.Name)} }}}}."));

        // An environment no deploy job has (a typo such as 'prod') would have its parameters required of none (#442).
        violations.AddRange(published
            .Where(environment => !deployed.Contains(environment))
            .Select(environment => $"publish.yml publishes the environment '{environment}', which no job of deploy.yml deploys; its parameters would be required of none."));

        violations.AddRange(deployed
            .Where(environment => !published.Contains(environment))
            .Select(environment => $"publish.yml never publishes '{environment}', which deploy.yml deploys; nothing checks its Bicep or names its parameters."));

        // $GITHUB_ENV reaches every later step of the job, the other environment's publish too, whatever guards the
        // step that writes to it.
        violations.AddRange(steps
            .Where(step => step.Script.Contains("GITHUB_ENV", StringComparison.Ordinal))
            .SelectMany(
                step => Named(step.Script).Distinct(StringComparer.Ordinal),
                (step, parameter) => $"publish.yml step '{step.Name}' writes {parameter} to $GITHUB_ENV, which every later step reads, the other environment's publish included; set it in the env of the steps that publish its environment."));

        // A publish whose environment this rule cannot read is refused, not passed (#445): a matrix's, a variable's, or
        // none at all, which the CLI takes as Production.
        violations.AddRange(steps.SelectMany(
            step => step.Unreadable,
            (step, shown) => $"publish.yml step '{step.Name}' runs aspire publish for an environment this rule cannot read ({shown}); name it, as -e staging."));

        violations.AddRange(Workflows.Jobs(deploy)
            .SelectMany(job => ParametersSet(deploy, job.Job))
            .Distinct(StringComparer.Ordinal)
            .Where(parameter => modules.Any(module => parameter.Contains($"-{module}-", StringComparison.Ordinal)))
            .Select(parameter => $"deploy.yml names a module in {parameter}; set the per-module parameters in a loop over src/Services/*/Host/Host.csproj, as publish.yml does."));

        return violations;
    }

    /// <summary>
    /// Every <c>Parameters__*</c> publish.yml sets for <paramref name="environment"/>: the workflow's and every job's
    /// <c>env</c>, the <c>env</c> of each step that is the environment's (<see cref="PublishStep.IsFor"/>), and every
    /// parameter a script names, whichever environment its step publishes.
    /// </summary>
    private static IEnumerable<string> RequiredFor(
        YamlNode publish,
        List<PublishStep> steps,
        string environment) =>
        Workflows.Env(publish)
            .Concat(Workflows.Jobs(publish).SelectMany(job => Workflows.Env(job.Job)))
            .Concat(steps.Where(step => step.IsFor(environment)).SelectMany(step => Workflows.Env(step.Step)))
            .Select(entry => entry.Name)
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
            .Concat(steps.SelectMany(step => Named(step.Script)));

    /// <summary>
    /// Every <c>Parameters__*</c> a job sets: the workflow's, the job's and its steps' <c>env</c>, and what its scripts
    /// write.
    /// </summary>
    private static IEnumerable<string> ParametersSet(
        YamlNode workflow,
        YamlNode job)
    {
        var steps = Workflows.Steps(job).ToList();
        return Workflows.Env(workflow).Concat(Workflows.Env(job)).Concat(steps.SelectMany(Workflows.Env))
            .Select(entry => entry.Name)
            .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
            .Concat(steps.SelectMany(step => Named(Workflows.Scalar(step, "run") ?? string.Empty)));
    }

    /// <summary>
    /// Every parameter a script names (<c>Parameters__messaging-$module-password=...</c>), up to its <c>=</c>.
    /// </summary>
    private static IEnumerable<string> Named(string script) => Written().Matches(script).Select(match => match.Value);

    private static IEnumerable<(string Name, string Value)> EnvSources(YamlNode workflow) =>
        Workflows.Env(workflow).Concat(Workflows.Jobs(workflow).SelectMany(job =>
            Workflows.Env(job.Job).Concat(Workflows.Steps(job.Job).SelectMany(Workflows.Env))));

    private static bool FromItsOwnName(
        string name,
        string value)
    {
        var expected = Conventional(name);
        return value.Trim() == $"${{{{ secrets.{expected} }}}}" || value.Trim() == $"${{{{ vars.{expected} }}}}";
    }

    /// <summary><c>Parameters__postgres-password</c> is <c>POSTGRES_PASSWORD</c>.</summary>
    private static string Conventional(string name) =>
        name[Prefix.Length..].Replace('-', '_').ToUpperInvariant();

    private static string[] ModuleNames(string root)
    {
        var services = Path.Combine(root, "src", "Services");
        return !Directory.Exists(services)
            ? []
            : [.. Directory.EnumerateFiles(services, "Host.csproj", SearchOption.AllDirectories)
                .Select(path => ModuleName().Match(File.ReadAllText(path)))
                .Where(match => match.Success)
                .Select(match => match.Groups[1].Value)];
    }

    [GeneratedRegex(@"Parameters__[A-Za-z0-9_.${}-]+")]
    private static partial Regex Written();

    /// <summary>
    /// A line whose first non-blank character is <c>#</c>: a comment, which publishes nothing. The script is read as
    /// text, not as shell: such a line inside a heredoc counts as one too, and a <c>#</c> after a command does not.
    /// </summary>
    [GeneratedRegex(@"^[ \t]*#.*$", RegexOptions.Multiline)]
    private static partial Regex Comment();

    /// <summary>The end of a line continued with <c>\</c>, joined to the next before a command is read.</summary>
    [GeneratedRegex(@"\\\r?\n")]
    private static partial Regex Continuation();

    /// <summary>One <c>aspire publish</c> command, to the end of its line.</summary>
    [GeneratedRegex(@"\baspire""?\s+publish\b[^\n]*")]
    private static partial Regex PublishCommand();

    /// <summary>
    /// <c>-e</c> or <c>--environment</c> and its value, after a space or <c>=</c>, in double, single or no quotes.
    /// </summary>
    [GeneratedRegex(@"(?:^|\s)(?:-e|--environment)(?:=|\s+)(?:""(?<value>[^""]*)""|'(?<value>[^']*)'|(?<value>[^\s""']+))")]
    private static partial Regex EnvironmentOption();

    /// <summary>An environment's name, as deploy.yml's jobs give it; no expression or variable is one.</summary>
    [GeneratedRegex("^[a-z][a-z0-9-]*$")]
    private static partial Regex Readable();

    [GeneratedRegex("<ModuleName>([^<]+)</ModuleName>")]
    private static partial Regex ModuleName();

    /// <summary>
    /// A step of publish.yml: its name, its script, the environments its <c>aspire publish</c> commands name, and, for
    /// each command whose environment cannot be read, what it gives instead (<c>'${{ matrix.environment }}'</c>, or
    /// <c>none</c>).
    /// </summary>
    private sealed record PublishStep(
        string Name,
        YamlNode Step,
        string Script,
        IReadOnlyCollection<string> Environments,
        IReadOnlyCollection<string> Unreadable)
    {
        public static PublishStep Read(
            string job,
            YamlNode step,
            int index)
        {
            var script = Workflows.Scalar(step, "run") ?? string.Empty;

            // A comment line is emptied, not removed, so a command continued onto it ends there, as in shell.
            var text = Continuation().Replace(Comment().Replace(script, string.Empty), " ");
            List<List<string>> commands = [.. PublishCommand().Matches(text).Select(command => Values(command.Value))];
            List<string> environments = [.. commands
                .Where(values => values.Count == 1 && Readable().IsMatch(values[0]))
                .Select(values => values[0])
                .Distinct(StringComparer.Ordinal)];
            List<string> unreadable = [.. commands
                .Where(values => values.Count != 1 || !Readable().IsMatch(values[0]))
                .Select(values => values.Count == 0 ? "none" : $"'{string.Join("', '", values)}'")];
            var name = Workflows.Scalar(step, "name") ?? Workflows.Scalar(step, "id") ?? $"#{index + 1} of job {job}";
            return new PublishStep(name, step, script, environments, unreadable);
        }

        /// <summary>The value of each <c>-e</c> or <c>--environment</c> a command gives.</summary>
        private static List<string> Values(string command) =>
            [.. EnvironmentOption().Matches(command).Select(option => option.Groups["value"].Value)];

        /// <summary>
        /// Whether the step's <c>env</c> belongs to <paramref name="environment"/>: the step publishes it, or publishes
        /// none this rule can read, and a placeholder that belongs to no environment's publish is required of each.
        /// </summary>
        public bool IsFor(string environment) => Environments.Count == 0 || Environments.Contains(environment);
    }
}

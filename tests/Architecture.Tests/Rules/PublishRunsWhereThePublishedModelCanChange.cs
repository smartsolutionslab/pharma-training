using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// <c>publish.yml</c> publishes both environments and compiles their Bicep (docs/adr/0005). A push to <c>main</c>
/// publishes every commit, whatever it changes, so what a pull request's filter misses shows there; a pull request
/// publishes only when it changes a file the published model is built from (#783). Those files are named here by what
/// they are, not read from <c>publish.yml</c>: the AppHost; the service hosts it finds and reads the flags of; the edge
/// and the MigrationRunner, projects of the model by their path; Contracts' integration events and the modules'
/// consumers, which become Service Bus topics, subscriptions and role assignments (docs/adr/0053); the build's
/// settings; the modules' build settings and Application projects, which name the assembly whose consumers the AppHost
/// reads; and the workflows that publish and deploy. The AppHost takes a consumer by its class's name, not its
/// file's, so a file of a module's Application that declares a class whose name ends in <c>Consumer</c>, with any
/// modifiers, partial or nested, a record included (positional or not, written <c>record</c> or <c>record class</c>)
/// and a record struct not, is a consumer's file whatever it is called. Every such file matches a pattern of
/// <c>on.pull_request.paths</c> and no other file does, so a change to a module's other code starts no publish. A
/// pattern is read as GitHub reads it and holds nothing but literal characters, <c>/</c>, <c>*</c> and <c>**</c>; the
/// repository's files are walked from its root, past <c>bin</c>, <c>obj</c>, <c>node_modules</c> and <c>.git</c>.
/// </summary>
public sealed partial class PublishRunsWhereThePublishedModelCanChange : IArchitectureRule
{
    /// <summary>How many of the files a pattern matches too many a message names.</summary>
    private const int Examples = 3;

    /// <summary>Every file of a module's Application, any of which may declare a consumer.</summary>
    private const string ApplicationSource = "src/Modules/*/*.Application/**/*.cs";

    private const string ConsumerReason = "each consumer is a Service Bus subscription of the Bicep, with its role assignments (docs/adr/0053)";

    private static readonly string[] Skipped = ["bin", "obj", "node_modules", ".git"];

    /// <summary>The filters that would keep a push to main from publishing every commit.</summary>
    private static readonly string[] Filters = ["paths", "paths-ignore"];

    /// <summary>Every directory, dot-named ones included; a link is not followed.</summary>
    private static readonly EnumerationOptions Directories = new() { AttributesToSkip = FileAttributes.ReparsePoint };

    private static readonly ConcurrentDictionary<string, Regex> Translated = new(StringComparer.Ordinal);

    /// <summary>
    /// The kinds of file the published model is built from, each with patterns of its own and why it counts.
    /// </summary>
    private static readonly ModelInput[] Inputs =
    [
        new("under src/AppHost/", ["src/AppHost/**"], "the AppHost is the published model itself"),
        new(
            "under src/Services/",
            ["src/Services/**"],
            "the AppHost finds every service host there and reads its Host.csproj's ModuleName, SendsMail, LinksToFrontend, ManagesAccounts and ActsThroughTheEdge"),
        new("under src/Edge/", ["src/Edge/**"], "the edge is a project of the model by its path"),
        new(
            "under src/MigrationRunner/",
            ["src/MigrationRunner/**"],
            "the MigrationRunner is a project of the published model by its path: the migrations job and every service's and Keycloak's init container"),
        new(
            "under src/Contracts/",
            ["src/Contracts/**"],
            "each integration event is a Service Bus topic of the Bicep (docs/adr/0053)"),
        new("that are a module's consumer", ["src/Modules/*/*.Application/**/*Consumer.cs"], ConsumerReason),
        new(
            "of the modules' build settings",
            ["src/Modules/Directory.Build.props"],
            "it gives every module's Application its AssemblyName, the name by which the AppHost finds the assembly whose consumers it reads"),
        new(
            "that are a module's Application project",
            ["src/Modules/*/*.Application/*.Application.csproj"],
            "the AppHost builds each one and reads the consumers of the assembly it names, and a project may set its own AssemblyName"),
        new(
            "of the build's settings",
            ["Directory.Build.props", "Directory.Packages.props", "global.json", "aspire.config.json"],
            "they decide the SDK, how the AppHost builds and the Aspire packages that write the Bicep"),
        new(
            "of the workflows that publish and deploy",
            [".github/workflows/publish.yml", ".github/workflows/deploy.yml", ".github/scripts/check-deploy-*.sh"],
            "a change to publish.yml, or to the deploy path whose parameters it names, gets a publish of the same commit"),
    ];

    public string Description => "publish.yml runs on every push to main, and on a pull request only when it changes a file the published model is built from.";

    public RuleScope Scope(ArchitectureModel model) => WorkflowScope.Of("publish.yml");

    /// <summary>An integration event no pattern of the pull request's paths matches.</summary>
    public RuleProbe Probe => RuleProbe.Planting(
        "src/Contracts/PlantedV1.cs",
        """
        namespace SmartSolutionsLab.PharmaTraining.Contracts;

        public sealed record PlantedV1;
        """).With(
        ".github/workflows/publish.yml",
        """
        on:
          push:
            branches: [main]
          pull_request:
            paths: [.github/workflows/publish.yml]
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var (publish, problem) = Workflows.Load(model, "publish.yml");
        if (publish is null) return [problem!];

        var root = model.Root;
        return Violations(publish, RepositoryFiles(root), file => File.ReadAllText(Path.Combine(root, file)));
    }

    /// <summary>
    /// The violations of <paramref name="publish"/>, a workflow's root mapping, where <paramref name="files"/> are the
    /// repository's files by their path from its root, with <c>/</c> between directories, and <paramref name="read"/>
    /// gives a file's text by that path.
    /// </summary>
    public static IEnumerable<string> Violations(
        YamlNode publish,
        IReadOnlyCollection<string> files,
        Func<string, string> read)
    {
        Ensure.That(publish).IsNotNull();
        Ensure.That(files).IsNotNull();
        Ensure.That(read).IsNotNull();

        var on = Workflows.Value(publish, "on");
        var (patterns, pullRequestViolations) = PullRequestPaths(on);
        if (pullRequestViolations.Count > 0) return pullRequestViolations;

        List<string> violations = [.. PushViolations(on)];
        violations.AddRange(patterns
            .Where(pattern => !Readable(pattern))
            .Select(pattern => $"publish.yml's on.pull_request.paths pattern '{pattern}' holds more than literal characters, '/', '*' and '**'; this rule cannot read it."));

        var readable = patterns.Where(Readable).ToList();
        var sorted = files.Order(StringComparer.Ordinal).ToList();
        foreach (var input in Inputs)
        {
            var missed = sorted
                .Where(input.Holds)
                .Where(file => !readable.Any(pattern => Matches(pattern, file)))
                .ToList();
            if (missed.Count == 0) continue;

            violations.Add($"publish.yml's on.pull_request.paths miss {Count(missed.Count)} {input.Files}, such as {missed[0]}: {input.Reason}.");
        }

        // The AppHost takes a consumer by its class's name (MessagingTopology), so a file of a module's Application that
        // declares one is a consumer's file, whatever it is called; one named after it is a consumer's file already.
        List<(string File, List<string> Consumers)> declaring = [.. sorted
            .Where(file => Matches(ApplicationSource, file) && !Inputs.Any(input => input.Holds(file)))
            .Select(file => (File: file, Consumers: DeclaredConsumers(read(file))))
            .Where(declared => declared.Consumers.Count > 0)];
        violations.AddRange(declaring
            .Where(declared => !readable.Any(pattern => Matches(pattern, declared.File)))
            .Select(declared => $"publish.yml's on.pull_request.paths miss {declared.File}, which declares {Named(declared.Consumers)}: {ConsumerReason}."));

        var others = sorted
            .Where(file => !Inputs.Any(input => input.Holds(file)))
            .Except(declaring.Select(declared => declared.File), StringComparer.Ordinal)
            .ToList();
        foreach (var pattern in readable)
        {
            var matched = others.Where(file => Matches(pattern, file)).ToList();
            if (matched.Count == 0) continue;

            violations.Add($"publish.yml's on.pull_request.paths pattern '{pattern}' matches {Count(matched.Count)} the published model is not built from, such as {string.Join(", ", matched.Take(Examples))}.");
        }

        return violations;
    }

    /// <summary>
    /// Whether GitHub's paths filter <paramref name="pattern"/> matches <paramref name="path"/>, a file's path from the
    /// repository's root: <c>**/</c> matches zero or more directories, <c>**</c> any characters, <c>*</c> any
    /// characters but <c>/</c>, and every other character itself.
    /// </summary>
    public static bool Matches(
        string pattern,
        string path)
    {
        Ensure.That(pattern).IsNotNull();
        Ensure.That(path).IsNotNull();

        return Translated.GetOrAdd(pattern, Translate).IsMatch(path);
    }

    /// <summary>The patterns of <c>on.pull_request.paths</c>, or why there are none to check (P2).</summary>
    private static (List<string> Patterns, List<string> Violations) PullRequestPaths(YamlNode? on)
    {
        if (!Triggers(on).Contains("pull_request", StringComparer.Ordinal))
        {
            return ([], ["publish.yml does not run on a pull request; it runs on one that changes a file the published model is built from, listed in on.pull_request.paths."]);
        }

        var pullRequest = Workflows.Value(on, "pull_request");
        List<string> violations = [];
        if (Workflows.Value(pullRequest, "paths-ignore") is not null)
        {
            violations.Add("publish.yml's on.pull_request has paths-ignore; the files the published model is built from are listed in paths, where this rule checks them.");
        }

        if (Workflows.Value(pullRequest, "paths") is not YamlSequenceNode paths)
        {
            violations.Add("publish.yml's on.pull_request has no paths list, so every pull request publishes; list the files the published model is built from in on.pull_request.paths.");
            return ([], violations);
        }

        List<string> patterns = [.. paths.Children.Select(Pattern)];
        return (patterns, violations);
    }

    /// <summary>A pattern as written, or what YAML made of an entry that is none, which is never readable.</summary>
    private static string Pattern(YamlNode entry) => entry is YamlScalarNode { Value: { } value } ? value : entry.ToString();

    /// <summary>
    /// A push to main publishes every commit, whatever it changes; no other branch's push publishes (P1).
    /// </summary>
    private static IEnumerable<string> PushViolations(YamlNode? on)
    {
        if (!Triggers(on).Contains("push", StringComparer.Ordinal))
        {
            yield return "publish.yml does not run on a push to main; main publishes every commit, so what a pull request's paths miss shows there.";
            yield break;
        }

        var push = Workflows.Value(on, "push");
        var branches = List(Workflows.Value(push, "branches"));
        if (!branches.SequenceEqual(["main"], StringComparer.Ordinal))
        {
            yield return $"publish.yml's on.push.branches is [{string.Join(", ", branches)}]; it is [main], so main publishes every commit and no other branch's push publishes.";
        }

        foreach (var filter in Filters.Where(filter => Workflows.Value(push, filter) is not null))
        {
            yield return $"publish.yml's on.push has {filter}; main publishes every commit, whatever it changes, so what a pull request's paths miss shows there.";
        }
    }

    /// <summary>The events a workflow's <c>on</c> names, as a mapping, a list or one name.</summary>
    private static List<string> Triggers(YamlNode? on) => on switch
    {
        YamlMappingNode mapping => [.. mapping.Children.Keys.OfType<YamlScalarNode>().Select(trigger => trigger.Value ?? string.Empty)],
        _ => List(on),
    };

    /// <summary>A sequence's scalars, or a scalar alone.</summary>
    private static List<string> List(YamlNode? node) => node switch
    {
        YamlSequenceNode sequence => [.. sequence.Children.OfType<YamlScalarNode>().Select(item => item.Value ?? string.Empty)],
        YamlScalarNode { Value: { Length: > 0 } value } => [value],
        _ => [],
    };

    private static bool Readable(string pattern) =>
        ReadablePattern().IsMatch(pattern) && !pattern.Contains("***", StringComparison.Ordinal);

    private static Regex Translate(string pattern) =>
        new($"^{Wildcard().Replace(Regex.Escape(pattern), Expression)}$", RegexOptions.CultureInvariant);

    /// <summary>What a wildcard of <see cref="Wildcard"/> matches, as a regular expression.</summary>
    private static string Expression(Match wildcard) => wildcard.Value switch
    {
        @"\*\*/" => "(?:.*/)?",
        @"\*\*" => ".*",
        _ => "[^/]*",
    };

    private static string Count(int count) => count == 1 ? "1 file" : $"{count} files";

    /// <summary>The classes named like a consumer that <paramref name="source"/> declares, nested ones included.</summary>
    private static List<string> DeclaredConsumers(string source) => [.. ConsumerDeclaration().Matches(source)
        .Select(declaration => declaration.Groups["name"].Value)
        .Distinct(StringComparer.Ordinal)];

    private static string Named(List<string> consumers) =>
        consumers.Count == 1 ? $"the consumer {consumers[0]}" : $"the consumers {string.Join(", ", consumers)}";

    /// <summary>
    /// Every file below <paramref name="root"/>, past bin, obj, node_modules and .git, by its path from it.
    /// </summary>
    private static List<string> RepositoryFiles(string root)
    {
        List<string> files = [];
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            files.AddRange(Directory.EnumerateFiles(directory)
                .Where(file => !Skipped.Contains(Path.GetFileName(file), StringComparer.Ordinal))
                .Select(file => Path.GetRelativePath(root, file).Replace('\\', '/')));
            foreach (var child in Directory.EnumerateDirectories(directory, "*", Directories)
                .Where(child => !Skipped.Contains(Path.GetFileName(child), StringComparer.Ordinal)))
            {
                pending.Push(child);
            }
        }

        return files;
    }

    /// <summary>
    /// Literal characters, <c>/</c> and <c>*</c>: no <c>?</c>, <c>+</c>, <c>[]</c>, <c>{}</c> or <c>!</c>.
    /// </summary>
    [GeneratedRegex(@"^[A-Za-z0-9._/*-]+$")]
    private static partial Regex ReadablePattern();

    /// <summary>A wildcard as <see cref="Regex.Escape(string)"/> writes it: <c>**/</c>, <c>**</c>, <c>*</c>.</summary>
    [GeneratedRegex(@"\\\*\\\*/|\\\*\\\*|\\\*")]
    private static partial Regex Wildcard();

    /// <summary>
    /// A class whose name ends in <c>Consumer</c>, with any modifiers, partial or nested, read as text: the AppHost takes
    /// every such class of a module's Application as a consumer. A record is a class too, written <c>record</c> or
    /// <c>record class</c>; a <c>record struct</c> is not, and the word after <c>record</c> is then no such name.
    /// </summary>
    [GeneratedRegex(@"\b(?:class|record)\s+(?<name>\w*Consumer)\b")]
    private static partial Regex ConsumerDeclaration();

    /// <summary>
    /// A kind of file the published model is built from: which, the patterns that find it, and why it counts.
    /// </summary>
    private sealed record ModelInput(
        string Files,
        IReadOnlyList<string> Patterns,
        string Reason)
    {
        /// <summary>Whether <paramref name="file"/> is of this kind.</summary>
        public bool Holds(string file) => Patterns.Any(pattern => Matches(pattern, file));
    }
}

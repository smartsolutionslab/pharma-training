using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A call or object creation whose two or more arguments sit on one line longer than
/// <see cref="MaximumLineLength"/> characters puts each argument on a line of its own, the first on the line after the
/// opening parenthesis. A call that fits stays on its line, and so does one of a single argument; attributes and calls
/// inside an interpolated string are not checked. Sources under <c>src/</c> and <c>tests/</c> are parsed; EF Core
/// migrations are generated and exempt.
/// </summary>
public sealed class ArgumentsOfALongCallAreOnePerLine : IArchitectureRule
{
    public const int MaximumLineLength = 120;

    private static readonly string[] SourceFolders = ["src", "tests"];

    private static readonly CSharpParseOptions ParseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Preview);

    public string Description => "A call that does not fit in 120 characters puts each argument on a line of its own.";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var root = RepositoryRoot();
        return SourceFiles(root).SelectMany(path => Violations(
            path,
            File.ReadAllText(Path.Combine(root, path)))).ToList();
    }

    /// <summary>The violations in one source file, one per long line; <paramref name="path"/> is relative to the repository root.</summary>
    public static IEnumerable<string> Violations(
        string path,
        string source)
    {
        var tree = CSharpSyntaxTree.ParseText(source, ParseOptions);
        var text = tree.GetText();
        HashSet<int> reported = [];
        foreach (var list in tree.GetRoot().DescendantNodes().OfType<ArgumentListSyntax>())
        {
            if (list.Arguments.Count < 2 || list.Ancestors().Any(ancestor => ancestor is InterpolationSyntax)) continue;

            var line = text.Lines.GetLineFromPosition(list.OpenParenToken.SpanStart);
            if (text.Lines.GetLineFromPosition(list.CloseParenToken.SpanStart).LineNumber != line.LineNumber) continue;

            if (line.Span.Length > MaximumLineLength && reported.Add(line.LineNumber))
            {
                yield return $"{path}:{line.LineNumber + 1}: the line is {line.Span.Length} characters long and passes {list.Arguments.Count} arguments on it. Break after the opening parenthesis and after every comma.";
            }
        }
    }

    private static IEnumerable<string> SourceFiles(string root) =>
        SourceFolders
            .SelectMany(folder => Directory.EnumerateFiles(
                Path.Combine(root, folder),
                "*.cs",
                SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(path => !path.Contains("/bin/", StringComparison.Ordinal)
                && !path.Contains("/obj/", StringComparison.Ordinal)
                && !path.Contains("/Migrations/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>The project root: the directory above the test output that holds build.proj.</summary>
    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "build.proj")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("build.proj not found above the test output directory.");
    }
}

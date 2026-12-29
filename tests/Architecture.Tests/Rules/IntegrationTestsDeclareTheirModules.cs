using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// Every test class of <c>tests/Integration.Tests</c> is tagged with the modules whose change can alter it, so a pull
/// request's CI runs the classes its change reaches: <c>[Trait("Module", "Billing")]</c>, once per module;
/// <c>[Trait("Module", "All")]</c> when any module's change can; <c>[Trait("Scope", "Platform")]</c> when only
/// shared code can. A module is a folder of <c>src/Modules</c>, so a misspelt one, which no change would ever select, is
/// named too. A class that inherits its tests, or its tags, from another class there counts with what it inherits. The
/// rule reads the sources and starts nothing.
/// </summary>
public sealed class IntegrationTestsDeclareTheirModules : IArchitectureRule
{
    private const string Folder = "tests/Integration.Tests/";

    private const string Advice = "Tag the class with each module whose change can alter it, with All when any module's can (or when in doubt), or with Platform when only shared code can.";

    /// <summary>How the test framework's test attributes begin.</summary>
    private static readonly string[] TestAttributes = ["Fact", "Theory"];

    public string Description => "Every integration test class is tagged with the modules whose change can alter it, All or Platform.";

    private static IEnumerable<SyntaxTree> Searched(ArchitectureModel model) =>
        model.Sources.Where(tree => tree.FilePath.StartsWith(Folder, StringComparison.Ordinal));

    public RuleScope Scope(ArchitectureModel model) =>
        Directory.Exists(Path.Combine(model.Root, Folder))
            ? RuleScope.Of($"the sources under {Folder}", Searched(model))
            : RuleScope.MayBeEmpty("a project without tests/Integration.Tests has no integration test to select");

    public RuleProbe Probe => RuleProbe.Planting(
        "tests/Integration.Tests/PlantedTests.cs",
        """
        [Trait("Module", "Planted")]
        public sealed class PlantedTests
        {
            [Fact]
            public void The_host_starts()
            {
            }
        }
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var modules = Repository.ModulesUnder(model.Root);
        var classes = Searched(model)
            .SelectMany(tree => tree.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
            .ToLookup(declaration => declaration.Identifier.ValueText, StringComparer.Ordinal);
        return classes
            .Where(parts => !parts.Any(part => part.Modifiers.Any(SyntaxKind.AbstractKeyword)))
            .Select(parts => (Declared: parts.First(), Parts: WithBases(parts.Key, classes)))
            .Where(found => found.Parts.Any(HasATest))
            .SelectMany(found => Violations(found.Declared, found.Parts, modules))
            .ToList();
    }

    private static IEnumerable<string> Violations(
        ClassDeclarationSyntax declared,
        IReadOnlyList<ClassDeclarationSyntax> parts,
        IReadOnlyList<string> modules)
    {
        var line = declared.Identifier.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
        var name = $"{declared.SyntaxTree.FilePath}:{line}: {declared.Identifier.ValueText}";
        var tags = parts.SelectMany(Tags).ToList();
        if (tags.Count == 0) return [$"{name}: no tag. {Advice}"];

        return tags
            .Where(tag => tag is not (("Module", "All") or ("Scope", "Platform")))
            .Where(tag => tag.Name == "Scope" || !modules.Contains(tag.Value, StringComparer.Ordinal))
            .Select(tag => $"{name}: {tag.Name}={tag.Value} is no module. {Advice}");
    }

    /// <summary>The parts of a class and of the classes there it inherits from.</summary>
    private static List<ClassDeclarationSyntax> WithBases(
        string name,
        ILookup<string, ClassDeclarationSyntax> classes)
    {
        List<string> names = [name];
        for (var index = 0; index < names.Count; index++)
        {
            names.AddRange(classes[names[index]]
                .SelectMany(part => part.BaseList?.Types ?? [])
                .Select(type => NameOf(type.Type))
                .Except(names, StringComparer.Ordinal)
                .ToList());
        }

        return [.. names.SelectMany(known => classes[known])];
    }

    private static bool HasATest(ClassDeclarationSyntax part) =>
        part.Members
            .OfType<MethodDeclarationSyntax>()
            .SelectMany(method => method.AttributeLists)
            .SelectMany(list => list.Attributes)
            .Select(attribute => NameOf(attribute.Name))
            .Any(name => TestAttributes.Any(test => name.StartsWith(test, StringComparison.Ordinal)));

    /// <summary>The tags on a part of a class: a value that is not a plain string counts as it is written.</summary>
    private static IEnumerable<(string Name, string Value)> Tags(ClassDeclarationSyntax part) =>
        part.AttributeLists
            .SelectMany(list => list.Attributes)
            .Where(attribute => NameOf(attribute.Name) is "Trait" or "TraitAttribute")
            .Select(attribute => attribute.ArgumentList?.Arguments.Select(argument => TextOf(argument.Expression)).ToList())
            .OfType<List<string>>()
            .Where(arguments => arguments is ["Module" or "Scope", _])
            .Select(arguments => (arguments[0], arguments[1]));

    /// <summary>The name itself: without its namespace, alias or type arguments.</summary>
    private static string NameOf(TypeSyntax type) =>
        type switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax qualified => qualified.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };

    private static string TextOf(ExpressionSyntax expression) =>
        expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
            ? literal.Token.ValueText
            : expression.ToString();
}

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A directory with a copy of <c>integration-shard.sh</c> and a <c>src/Modules</c> and <c>tests/Integration.Tests</c>
/// of the test's own, for a selection over classes the project does not have (#784). Deleted when disposed.
/// </summary>
public sealed class ShardTree : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("shard-tree-").FullName;

    private readonly string tests;

    public ShardTree(
        string script,
        params string[] modules)
    {
        foreach (var module in modules)
        {
            Directory.CreateDirectory(Path.Combine(root, "src", "Modules", module));
        }

        tests = Directory.CreateDirectory(Path.Combine(root, "tests", "Integration.Tests")).FullName;
        Script = Path.Combine(
            Directory.CreateDirectory(Path.Combine(root, ".github", "scripts")).FullName,
            "integration-shard.sh");
        File.Copy(script, Script);
    }

    /// <summary>The copy, which works on this directory, since the script finds its repository from its own place.</summary>
    public string Script { get; }

    /// <summary>Writes a file into this directory's <c>tests/Integration.Tests</c>.</summary>
    public void Write(
        string name,
        string content) => File.WriteAllText(Path.Combine(tests, name), content);

    public void Dispose() => Directory.Delete(root, recursive: true);
}

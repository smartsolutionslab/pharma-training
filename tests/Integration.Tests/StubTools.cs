namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A directory with a stub test host, which lists two classes, and a stub <c>dotnet</c>, which prints that it ran and its
/// arguments, for running <c>integration-shard.sh</c> without starting anything real (#521). Deleted when disposed.
/// </summary>
public sealed class StubTools : IDisposable
{
    /// <summary>What the stub <c>dotnet</c> prints first.</summary>
    public const string DotnetRan = "stub dotnet ran:";

    public StubTools()
    {
        Directory = Path.Combine(Path.GetTempPath(), $"integration-shard-{Guid.CreateVersion7():N}");
        System.IO.Directory.CreateDirectory(Directory);

        var host = Path.Combine(Directory, "Integration.Tests");
        Write(
            host,
            "#!/usr/bin/env bash\nprintf '%s\\n' SmartSolutionsLab.Stub.FirstTests SmartSolutionsLab.Stub.SecondTests\n");
        Write(Path.Combine(Directory, "dotnet"), $"#!/usr/bin/env bash\necho \"{DotnetRan} $*\"\n");

        Environment = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["INTEGRATION_TESTS_HOST"] = host,
            ["PATH"] = $"{Directory}{Path.PathSeparator}{System.Environment.GetEnvironmentVariable("PATH")}",
        };
    }

    /// <summary>The directory holding both stubs; it doubles as the coverage directory the script asks for.</summary>
    public string Directory { get; }

    /// <summary>The environment that points the script at the stubs.</summary>
    public IReadOnlyDictionary<string, string> Environment { get; }

    public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);

    private static void Write(
        string path,
        string script)
    {
        File.WriteAllText(path, script);
        // The script runs under bash, so only a Unix runner reaches it; Windows has no execute bit to set.
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}

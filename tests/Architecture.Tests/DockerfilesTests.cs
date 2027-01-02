namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// A pull request that changes a Dockerfile runs the rules that read it: affected.sh finds them by the names
/// Dockerfiles.cs quotes, and a pattern it cannot read would leave the rules to main's full run (docs/adr/0066).
/// </summary>
public class DockerfilesTests
{
    [Theory]
    [InlineData("Dockerfile")]
    [InlineData("Dockerfile.tools")]
    [InlineData("tools.Dockerfile")]
    [InlineData("tools.Dockerfile.dev")]
    [InlineData("Containerfile")]
    [InlineData("Containerfile.tools")]
    [InlineData("tools.Containerfile")]
    [InlineData("tools.Containerfile.dev")]
    public async Task A_change_to_a_Dockerfile_under_web_runs_the_tests_that_read_it(string name)
    {
        Dictionary<string, string> environment = new(StringComparer.Ordinal)
        {
            ["NAME"] = name,
            ["READER"] = Path.Combine(Repository.Root, "tests", "Architecture.Tests", "Dockerfiles.cs"),
            ["SCRIPT"] = Path.Combine(Repository.Root, ".github", "scripts", "affected.sh"),
        };
        var repository = Directory.CreateTempSubdirectory("dockerfiles-").FullName;
        try
        {
            var (exitCode, output) = await WorkflowSteps.RunBashAsync(
                repository,
                """
                git init --quiet
                git config user.name test
                git config user.email test@example.invalid
                mkdir -p tests/Architecture.Tests web
                cp "$READER" tests/Architecture.Tests/
                git add --all
                git commit --quiet --message start
                echo 'FROM node:26' > "web/$NAME"
                git add --all
                git commit --quiet --message change
                bash "$SCRIPT" HEAD^1
                """,
                environment);

            exitCode.ShouldBe(0, output);
            output.ShouldContain("backend=true");
            Dockerfiles.Under(repository).ShouldBe([Path.Combine(repository, "web", name)]);
        }
        finally
        {
            Directory.Delete(repository, recursive: true);
        }
    }

    [Theory]
    [InlineData("Dockerfiles.cs")]
    [InlineData("MyDockerfile")]
    [InlineData("Dockerfile-notes")]
    public void A_file_whose_name_only_holds_the_word_is_no_Dockerfile(string name)
    {
        var folder = Directory.CreateTempSubdirectory("dockerfiles-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(folder, name), "FROM node:24");

            Dockerfiles.Under(folder).ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}

using Aspire.Hosting;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The AppHost reads whether a service host calls other modules through the edge from its own project, as it reads
/// <c>&lt;SendsMail&gt;</c>: <c>&lt;ActsThroughTheEdge&gt;</c> beside <c>&lt;ModuleName&gt;</c>, absent meaning false, true
/// or false in any letter case, and any other value stops the AppHost naming the project and the value (#616, D10). The
/// projects here are temporary files; nothing is built or started.
/// </summary>
[Trait("Scope", "Platform")]
public sealed class ServiceHostActsThroughTheEdgeTests : IDisposable
{
    private readonly string directory = Path.Combine(
        Path.GetTempPath(),
        "pharma-training-acts-through-the-edge",
        Guid.CreateVersion7().ToString("N"));

    public ServiceHostActsThroughTheEdgeTests() => Directory.CreateDirectory(directory);

    [Fact]
    public void A_host_without_ActsThroughTheEdge_does_not()
    {
        var project = Project(actsThroughTheEdge: null);

        ServiceHostProjects.ActsThroughTheEdge(project).ShouldBeFalse();
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("True", true)]
    [InlineData("false", false)]
    public void ActsThroughTheEdge_true_in_any_case_acts_through_the_edge(
        string value,
        bool acts)
    {
        var project = Project(value);

        ServiceHostProjects.ActsThroughTheEdge(project).ShouldBe(
            acts,
            $"<ActsThroughTheEdge>{value}</ActsThroughTheEdge>");
    }

    [Fact]
    public void ActsThroughTheEdge_with_another_value_stops_the_apphost_naming_the_project()
    {
        var project = Project("yes");

        var stopped = Should.Throw<InvalidOperationException>(() => ServiceHostProjects.ActsThroughTheEdge(project));

        stopped.Message.ShouldContain(project, Case.Sensitive);
        stopped.Message.ShouldContain("<ActsThroughTheEdge>", Case.Sensitive);
    }

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>A service host's project file as <c>fabric add-module</c> writes it, with or without the flag.</summary>
    private string Project(string? actsThroughTheEdge)
    {
        var path = Path.Combine(directory, Guid.CreateVersion7().ToString("N"), "Host", "Host.csproj");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var flag = actsThroughTheEdge is null
            ? string.Empty
            : $"\n    <ActsThroughTheEdge>{actsThroughTheEdge}</ActsThroughTheEdge>";
        File.WriteAllText(path, $"""
            <Project Sdk="Microsoft.NET.Sdk.Web">

              <PropertyGroup>
                <RootNamespace>SmartSolutionsLab.PharmaTraining.Services.Sample.Host</RootNamespace>
                <ModuleName>sample</ModuleName>{flag}
              </PropertyGroup>

            </Project>
            """);
        return path;
    }
}

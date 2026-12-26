namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Which stop, if any, refuses a request before it is sent (#580, #584): the stop of the service the request's path names
/// through the edge, also behind the edge's <c>/api</c> prefix, in any letter case as the edge matches both; and, while the edge itself is stopped, the edge's stop for
/// any request through it. Nothing for a request elsewhere, or for a service that runs again.
/// </summary>
[Trait("Scope", "Platform")]
public class StoppedServiceLookupTests
{
    private const string Edge = "host";
    private static readonly Uri EdgeAddress = new("http://localhost:5100");
    private static readonly IReadOnlyList<string> Services = [Edge, "compliance", "learning"];
    private static readonly DateTimeOffset At = new(2026, 12, 3, 6, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("/compliance/me/assignments")]
    [InlineData("/api/compliance/me/assignments")]
    [InlineData("/API/compliance/me/assignments")]
    [InlineData("/Api/Compliance/me/assignments")]
    [InlineData("/COMPLIANCE/me/assignments")]
    public void A_request_to_a_stopped_service_finds_its_stop_with_or_without_the_api_prefix_in_any_case(string path)
    {
        var stop = new ServiceStop("compliance", "Finished", -1, At);

        var found = StoppedServiceLookup.StopFor(
            new Uri(EdgeAddress, path),
            EdgeAddress,
            Edge,
            Services,
            States(("compliance", "Finished")),
            [stop]);

        found.ShouldBe(stop);
    }

    [Theory]
    [InlineData("/compliance/me/assignments")]
    [InlineData("/api/learning/sessions")]
    [InlineData("/me")]
    public void While_the_edge_is_stopped_every_request_through_it_finds_the_edges_stop(string path)
    {
        var stop = new ServiceStop(Edge, "Exited", -1, At);

        var found = StoppedServiceLookup.StopFor(
            new Uri(EdgeAddress, path),
            EdgeAddress,
            Edge,
            Services,
            States((Edge, "Exited")),
            [stop]);

        found.ShouldBe(stop);
    }

    [Theory]
    [InlineData("/compliance/me/assignments")]
    [InlineData("/api/compliance/me/assignments")]
    [InlineData("/apiary/compliance")]
    public void A_service_that_runs_again_or_a_path_that_names_none_finds_nothing(string path)
    {
        var stop = new ServiceStop("compliance", "Finished", -1, At);

        var found = StoppedServiceLookup.StopFor(
            new Uri(EdgeAddress, path),
            EdgeAddress,
            Edge,
            Services,
            States(("compliance", "Running")),
            [stop]);

        found.ShouldBeNull();
    }

    [Fact]
    public void A_request_elsewhere_finds_nothing_even_while_the_edge_is_stopped()
    {
        var stop = new ServiceStop(Edge, "Exited", -1, At);

        var found = StoppedServiceLookup.StopFor(
            new Uri("http://localhost:8080/realms/pharma-training"),
            EdgeAddress,
            Edge,
            Services,
            States((Edge, "Exited")),
            [stop]);

        found.ShouldBeNull();
    }

    private static Dictionary<string, string> States(params (string Service, string State)[] states) =>
        states.ToDictionary(state => state.Service, state => state.State, StringComparer.Ordinal);
}

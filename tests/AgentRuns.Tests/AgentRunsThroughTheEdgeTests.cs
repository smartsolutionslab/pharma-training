namespace SmartSolutionsLab.PharmaTraining.AgentRuns.Tests;

/// <summary>
/// The edge asks the service before it sends a run's body (<c>Expect: 100-continue</c>), so the service's refusal of a
/// body over the limit reaches the caller instead of a 502.
/// </summary>
public class AgentRunsThroughTheEdgeTests
{
    private const string Path = "/agents/sample";

    private const string Run = """
        {
          "threadId": "thread-1", "runId": "run-1", "state": {}, "tools": [], "context": [],
          "messages": [{ "id": "message-1", "role": "user", "content": "How many?" }]
        }
        """;

    [Fact]
    public async Task A_body_that_declares_a_length_over_the_limit_is_refused_before_any_of_it_arrives()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AgentHost.StartAsync(cancellationToken);
        await using var edge = await EdgeInFront.StartAsync(host.Address, cancellationToken);
        using var sender = await HeldSender.ConnectAsync(edge.Address, cancellationToken);

        await sender.SendAsync(RefusedBody.Declared(Path).Head, cancellationToken);
        var answer = await sender.ReadUntilAsync(RefusedBody.Code, cancellationToken);

        answer.ShouldStartWith("HTTP/1.1 413 ");
        answer.ShouldContain(RefusedBody.Code);
        host.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_chunked_body_whose_rest_comes_after_the_service_has_refused_it_is_answered_with_the_refusal()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AgentHost.StartAsync(cancellationToken);
        await using var edge = await EdgeInFront.StartAsync(host.Address, cancellationToken);
        using var sender = await HeldSender.ConnectAsync(edge.Address, cancellationToken);
        var body = RefusedBody.Chunked(Path);

        await sender.SendAsync(body.Head + body.Start, cancellationToken);
        await host.Answered.WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);
        await sender.SendAsync(body.Rest, cancellationToken);
        var answer = await sender.ReadUntilAsync(RefusedBody.Code, cancellationToken);

        answer.ShouldStartWith("HTTP/1.1 413 ");
        answer.ShouldContain(RefusedBody.Code);
        host.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_run_is_answered()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AgentHost.StartAsync(cancellationToken);
        await using var edge = await EdgeInFront.StartAsync(host.Address, cancellationToken);
        using var sender = await HeldSender.ConnectAsync(edge.Address, cancellationToken);

        await sender.SendAsync(RunRequest(), cancellationToken);
        var answer = await sender.ReadUntilAsync("RUN_FINISHED", cancellationToken);

        answer.ShouldStartWith("HTTP/1.1 200 ");
        answer.ShouldContain("Counted.");
        host.Runs.Count.ShouldBe(1);
    }

    /// <summary>The edge waits for <c>100 Continue</c> without a timeout of its own (docs/adr/0021).</summary>
    [Fact]
    public async Task A_service_that_never_answers_the_expectation_is_answered_504_and_never_gets_the_body()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var service = new SilentService();
        var activityTimeout = TimeSpan.FromSeconds(2);
        await using var edge = await EdgeInFront.StartAsync(service.Address, cancellationToken, activityTimeout);
        using var sender = await HeldSender.ConnectAsync(edge.Address, cancellationToken);
        var arrives = service.ReceiveAsync(cancellationToken);

        await sender.SendAsync(RunRequest(), cancellationToken);
        var answer = await sender.ReadUntilAsync("\r\n\r\n", cancellationToken);

        answer.ShouldStartWith("HTTP/1.1 504 ");
        var request = await arrives;
        request.ShouldContain("Expect: 100-continue");
        request.ShouldEndWith("\r\n\r\n", customMessage: "the edge sent body bytes");
    }

    private static string RunRequest() => RefusedBody.Request(Path, $"Content-Length: {Run.Length}") + Run;
}

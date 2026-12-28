using System.Text;

namespace SmartSolutionsLab.PharmaTraining.AgentRuns.Tests;

/// <summary>A caller still sending a body the host has refused gets the answer: the host reads off the rest.</summary>
public class RefusedBodyTests
{
    private const string Path = "/sample/agents/sample";

    private const string Run = """
        {
          "threadId": "thread-1", "runId": "run-1", "state": {}, "tools": [], "context": [],
          "messages": [{ "id": "message-1", "role": "user", "content": "How many?" }]
        }
        """;

    [Fact]
    public Task The_rest_of_a_refused_body_that_declares_its_length_is_read_off() =>
        IsAnsweredAndReadToItsEndAsync(RefusedBody.Declared(Path));

    [Fact]
    public Task The_rest_of_a_refused_chunked_body_is_read_off() =>
        IsAnsweredAndReadToItsEndAsync(RefusedBody.Chunked(Path));

    /// <summary>
    /// The rest is sent only after the answer has come. A host that has closed the connection fails the sending; one
    /// that has read the rest answers the next request on the same connection.
    /// </summary>
    private static async Task IsAnsweredAndReadToItsEndAsync(RefusedBody body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await AgentHost.StartAsync(cancellationToken);
        using var sender = await HeldSender.ConnectAsync(host.Address, cancellationToken);

        await sender.SendAsync(body.Head + body.Start, cancellationToken);
        var refusal = await sender.ReadUntilAsync(RefusedBody.Code, cancellationToken);
        await sender.SendAsync(body.Rest, cancellationToken);
        var next = RefusedBody.Request(Path, $"Content-Length: {Encoding.UTF8.GetByteCount(Run)}");
        await sender.SendAsync(next + Run, cancellationToken);
        var answer = await sender.ReadUntilAsync("RUN_FINISHED", cancellationToken);

        refusal.ShouldStartWith("HTTP/1.1 413 ");
        refusal.ShouldContain(RefusedBody.Code);
        answer.ShouldContain("HTTP/1.1 200 ");
        host.Runs.Count.ShouldBe(1);
    }
}

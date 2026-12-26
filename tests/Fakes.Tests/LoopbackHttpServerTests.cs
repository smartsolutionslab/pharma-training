using System.Net;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Fakes.Tests;

/// <summary>
/// The loopback HTTP server a test stands in for a service with: it binds a port of its own on 127.0.0.1, with no window
/// in which another process takes it, answers through the test's handler, and reports the handler's exceptions instead
/// of hiding them behind a 500 nobody reads.
/// </summary>
public class LoopbackHttpServerTests
{
    [Fact]
    public async Task The_server_answers_through_its_handler_on_a_loopback_address()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var server = await LoopbackHttpServer.StartAsync(
            context => context.Response.WriteAsync(
                $"{context.Request.Method} {context.Request.Path}",
                cancellationToken),
            cancellationToken);
        using var client = new HttpClient();

        var answer = await client.GetStringAsync(new Uri(server.Address, "/ping"), cancellationToken);

        answer.ShouldBe("GET /ping");
        server.Address.Host.ShouldBe("127.0.0.1");
        server.Address.Port.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Servers_started_at_the_same_time_each_bind_a_port_of_their_own()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var servers = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => LoopbackHttpServer.StartAsync(
            context => context.Response.WriteAsync("up", cancellationToken),
            cancellationToken)));
        try
        {
            servers.Select(server => server.Address.Port).Distinct().Count().ShouldBe(20);
            using var client = new HttpClient();
            foreach (var server in servers)
            {
                (await client.GetStringAsync(server.Address, cancellationToken)).ShouldBe("up");
            }
        }
        finally
        {
            foreach (var server in servers)
            {
                await server.DisposeAsync();
            }
        }
    }

    [Fact]
    public async Task A_handler_that_throws_answers_500_and_disposing_the_server_reports_the_exception()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var server = await LoopbackHttpServer.StartAsync(
            _ => throw new InvalidOperationException("the stand-in broke"),
            cancellationToken);
        using var client = new HttpClient();

        using var response = await client.GetAsync(server.Address, cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        var reported = await Should.ThrowAsync<AggregateException>(() => server.DisposeAsync().AsTask());
        reported.InnerExceptions.ShouldHaveSingleItem();
        reported.InnerExceptions[0].Message.ShouldBe("the stand-in broke");
    }

    [Fact]
    public async Task A_handler_that_throws_after_its_client_gave_up_is_still_reported()
    {
        var reported = await FailuresAfterTheClientLeft(new InvalidOperationException("the stand-in broke after its client left"));

        reported.ShouldHaveSingleItem();
        reported[0].Message.ShouldBe("the stand-in broke after its client left");
    }

    [Fact]
    public async Task An_io_failure_of_the_handlers_own_after_its_client_gave_up_is_still_reported()
    {
        var reported = await FailuresAfterTheClientLeft(new FileNotFoundException("the stand-in's fixture is missing"));

        reported.ShouldHaveSingleItem();
        reported[0].Message.ShouldBe("the stand-in's fixture is missing");
    }

    [Fact]
    public async Task A_cancellation_of_the_handlers_own_after_its_client_gave_up_is_still_reported()
    {
        var reported = await FailuresAfterTheClientLeft(new OperationCanceledException("the stand-in timed out on its own"));

        reported.ShouldHaveSingleItem();
        reported[0].Message.ShouldBe("the stand-in timed out on its own");
    }

    [Fact]
    public async Task A_handler_cancelled_because_its_client_gave_up_is_not_reported()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var waiting = new TaskCompletionSource();
        var server = await LoopbackHttpServer.StartAsync(
            async context =>
            {
                waiting.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, context.RequestAborted);
            },
            cancellationToken);
        using var client = new HttpClient();
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var call = client.GetAsync(server.Address, giveUp.Token);
        await waiting.Task.WaitAsync(cancellationToken);
        await giveUp.CancelAsync();
        await Should.ThrowAsync<TaskCanceledException>(() => call);

        // Disposing waits for the handler and throws whatever it kept.
        await server.DisposeAsync();
    }

    /// <summary>
    /// Starts a server whose handler waits until its client gives up, then throws <paramref name="failure"/>; returns
    /// what disposing the server reports.
    /// </summary>
    private static async Task<IReadOnlyList<Exception>> FailuresAfterTheClientLeft(Exception failure)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var waiting = new TaskCompletionSource();
        var server = await LoopbackHttpServer.StartAsync(
            async context =>
            {
                var abandoned = new TaskCompletionSource();
                using var registration = context.RequestAborted.Register(() => abandoned.TrySetResult());
                waiting.TrySetResult();
                await abandoned.Task;
                throw failure;
            },
            cancellationToken);
        using var client = new HttpClient();
        using var giveUp = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var call = client.GetAsync(server.Address, giveUp.Token);
        await waiting.Task.WaitAsync(cancellationToken);
        await giveUp.CancelAsync();
        await Should.ThrowAsync<TaskCanceledException>(() => call);

        var reported = await Should.ThrowAsync<AggregateException>(() => server.DisposeAsync().AsTask());
        return reported.InnerExceptions;
    }

    [Fact]
    public async Task A_failure_the_test_took_is_not_reported_again()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var server = await LoopbackHttpServer.StartAsync(
            _ => throw new InvalidOperationException("expected"),
            cancellationToken);
        using var client = new HttpClient();
        using var response = await client.GetAsync(server.Address, cancellationToken);

        var failures = server.TakeFailures();

        failures.ShouldHaveSingleItem();
        failures[0].Message.ShouldBe("expected");
        await server.DisposeAsync();
    }
}

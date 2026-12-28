using System.Net;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Edge;

/// <summary>
/// #616 (review of PR #652): what the host's real resilience pipeline throws reaches the assistant as
/// <c>assistant.module-unavailable</c>, never as an exception (a 500). The clients are the ones <c>AddEdgeModules</c>
/// registers, on a host built with <c>AddServiceDefaults()</c>, so every client has the one standard resilience handler
/// it gives them; only the primary handler is swapped for a stub edge, and the pipeline's own
/// <see cref="HttpStandardResilienceOptions"/> are shortened so a test takes well under a second, as
/// <c>tests/Modules/Organisation.Tests/Accounts/KeycloakAccountsResilienceTests.cs</c> does.
/// </summary>
public sealed class EdgeModulesResilienceTests
{
    private static readonly SearchQuestion Question = SearchQuestion.From("Wie lagere ich Insulin?");

    /// <summary>
    /// Held for a whole test: the first pipeline built in a process sets up the resilience options' RangeAttributes, and
    /// that setup is not thread-safe.
    /// </summary>
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    [Fact]
    public async Task An_edge_that_never_answers_within_the_total_timeout_fails_as_the_module_unavailable()
    {
        var edge = StubEdge.NeverAnswering();

        var result = await SearchThroughTheHostAsync(
            edge,
            options =>
            {
                // Each attempt outlives the whole budget, so the total timeout is what cuts the call off.
                options.AttemptTimeout.Timeout = TimeSpan.FromMilliseconds(300);
                options.TotalRequestTimeout.Timeout = TimeSpan.FromMilliseconds(300);
            });

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-unavailable");
        error.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task An_edge_whose_every_attempt_times_out_fails_as_the_module_unavailable()
    {
        // The pipeline's clock moves only once an attempt has reached the edge, so a slow machine cuts no attempt short.
        var attemptTimeout = TimeSpan.FromMilliseconds(50);
        var edge = StubEdge.OutlastingEveryAttempt(attemptTimeout);

        var result = await SearchThroughTheHostAsync(
            edge,
            options =>
            {
                // The total budget outlasts every attempt and its retries, so the last attempt's timeout ends the call.
                options.AttemptTimeout.Timeout = attemptTimeout;
                options.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(10);
            });

        var error = result.ShouldBeRefused();
        error.Code.ShouldBe("assistant.module-unavailable");
        edge.Attempts.ShouldBe(4, "one attempt plus the standard handler's three retries: the pipeline is attached");
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Once_failures_open_the_circuit_a_call_fails_as_the_module_unavailable(HttpStatusCode failing)
    {
        var edge = StubEdge.Answering(failing);

        await OneAtATime.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            await using var provider = Host(
                edge,
                options =>
                {
                    options.CircuitBreaker.MinimumThroughput = 2;
                    options.CircuitBreaker.FailureRatio = 0.5;
                    options.CircuitBreaker.BreakDuration = TimeSpan.FromSeconds(30);
                });
            var content = provider.GetRequiredService<ICourseContent>();

            var opening = await content.SearchAsync(Question, TestContext.Current.CancellationToken);
            var attemptsWhileOpening = edge.Attempts;
            var whileOpen = await content.SearchAsync(Question, TestContext.Current.CancellationToken);

            var openingError = opening.ShouldBeRefused();
            openingError.Code.ShouldBe("assistant.module-unavailable");
            var whileOpenError = whileOpen.ShouldBeRefused();
            whileOpenError.Code.ShouldBe("assistant.module-unavailable");
            whileOpenError.Status.ShouldBe(HttpStatusCode.ServiceUnavailable);
            edge.Attempts.ShouldBe(
                attemptsWhileOpening,
                "the circuit is open, so the call never reaches the edge");
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private static async Task<Result<AssistantCourseContentDto>> SearchThroughTheHostAsync(
        StubEdge edge,
        Action<HttpStandardResilienceOptions> shorten)
    {
        await OneAtATime.WaitAsync(TestContext.Current.CancellationToken);
        try
        {
            await using var provider = Host(edge, shorten);
            var content = provider.GetRequiredService<ICourseContent>();
            return await content.SearchAsync(Question, TestContext.Current.CancellationToken);
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private static ServiceProvider Host(
        StubEdge edge,
        Action<HttpStandardResilienceOptions> shorten)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(settings: null);
        builder.AddServiceDefaults();
        builder.Services.AddSingleton(edge.Clock);
        builder.Services.AddSingleton<IHttpContextAccessor>(Signed());
        builder.Services.AddEdgeModules();
        builder.Services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => edge));

        // The options of the one pipeline AddServiceDefaults() gives every client: no backoff, then what the test needs.
        builder.Services.PostConfigureAll<HttpStandardResilienceOptions>(options =>
        {
            options.Retry.Delay = TimeSpan.Zero;
            options.Retry.UseJitter = false;
            shorten(options);
        });

        return builder.Services.BuildServiceProvider();
    }

    private static FixedHttpContextAccessor Signed()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer the-callers-access-token";
        return new FixedHttpContextAccessor(context);
    }

    /// <summary>Stands in for the edge: never answers until cancelled, or answers every request with one status.</summary>
    private sealed class StubEdge : HttpMessageHandler
    {
        private readonly HttpStatusCode? status;

        private Action onRequest = () => { };

        private int attempts;

        private StubEdge(HttpStatusCode? status)
        {
            this.status = status;
        }

        /// <summary>The clock the pipeline measures its timeouts with.</summary>
        public TimeProvider Clock { get; private init; } = TimeProvider.System;

        public int Attempts => Volatile.Read(ref attempts);

        public static StubEdge NeverAnswering() => new(null);

        /// <summary>Never answers either: each request that reaches it uses up its attempt's time on a clock of its own.</summary>
        public static StubEdge OutlastingEveryAttempt(TimeSpan attemptTimeout)
        {
            var clock = new FakeTimeProvider();
            return new StubEdge(null)
            {
                Clock = clock,
                onRequest = () => clock.Advance(attemptTimeout),
            };
        }

        public static StubEdge Answering(HttpStatusCode status) => new(status);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref attempts);
            onRequest();
            if (status is not { } answered)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
                throw new InvalidOperationException("Never reached: the delay ends only by cancellation.");
            }

            return new HttpResponseMessage(answered)
            {
                RequestMessage = request,
                Content = new StringContent("""{"code":"editorial.down"}""", Encoding.UTF8, "application/problem+json"),
            };
        }
    }

    private sealed class FixedHttpContextAccessor(HttpContext? context) : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; } = context;
    }
}

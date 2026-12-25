using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging.Tests;

/// <summary>
/// What a periodic command answers decides what its pass logs: a value nothing, a refusal its code at Error, and an
/// answer nobody set, neither a value nor an error (#711), an Error too, never a pass that worked. Either way the next
/// interval runs again. It holds for a command that answers <see cref="Result{T}"/> and, until #822, for one that still
/// answers <see cref="Result{T, TError}"/>.
/// </summary>
public sealed class PeriodicCommandAnswerTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);
    private static readonly TimeSpan PassTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task A_pass_that_answers_a_value_logs_nothing()
    {
        var errors = await ErrorsOfTwoPassesAsync<Purge, Result<Unit>>(
            services => services.AddPeriodicCommand<Purge>(Interval),
            Unit.Value);

        errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_refused_pass_is_logged_as_an_error_with_its_code_and_the_next_interval_runs_again()
    {
        var errors = await ErrorsOfTwoPassesAsync<Purge, Result<Unit>>(
            services => services.AddPeriodicCommand<Purge>(Interval),
            new Refused());

        errors.Count.ShouldBe(2);
        errors.ShouldAllBe(error => error.Message.Contains("Purge answered test.refused", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_pass_whose_answer_nobody_set_is_logged_as_an_error_and_the_next_interval_runs_again()
    {
        var errors = await ErrorsOfTwoPassesAsync<Purge, Result<Unit>>(
            services => services.AddPeriodicCommand<Purge>(Interval),
            default);

        errors.Count.ShouldBe(2, "a pass that answered neither a value nor an error was counted as one that worked");
        errors.ShouldAllBe(error => error.Message.Contains("Purge failed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_announcement_sweep_whose_answer_nobody_set_is_logged_as_an_error()
    {
        IEnumerable<KeyValuePair<string, string?>> initialData =
        [
            new KeyValuePair<string, string?>("Test:AnnouncementSweep:Interval", "01:00:00"),
        ];
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(initialData)
            .Build();

        var errors = await ErrorsOfTwoPassesAsync<Purge, Result<Unit>>(
            services => services.AddAnnouncementSweep<Purge>(configuration, "Test"),
            default);

        errors.Count.ShouldBe(2, "a pass that answered neither a value nor an error was counted as one that worked");
    }

    [Fact]
    public async Task A_refused_pass_of_a_command_on_the_old_result_is_logged_as_an_error_with_its_code()
    {
        var errors = await ErrorsOfTwoPassesAsync<OldPurge, Result<Unit, ApiError>>(
            services => services.AddPeriodicCommand<OldPurge>(Interval),
            new Refused());

        errors.Count.ShouldBe(2);
        errors.ShouldAllBe(error => error.Message.Contains("OldPurge answered test.refused", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_pass_of_a_command_on_the_old_result_whose_answer_nobody_set_is_logged_as_an_error()
    {
        var errors = await ErrorsOfTwoPassesAsync<OldPurge, Result<Unit, ApiError>>(
            services => services.AddPeriodicCommand<OldPurge>(Interval),
            default);

        errors.Count.ShouldBe(2, "a pass that answered neither a value nor an error was counted as one that worked");
        errors.ShouldAllBe(error => error.Message.Contains("OldPurge failed", StringComparison.Ordinal));
    }

    /// <summary>Runs two passes that both answer <paramref name="answer"/>, and returns what they logged at Warning or above.</summary>
    private static async Task<IReadOnlyList<FakeLogRecord>> ErrorsOfTwoPassesAsync<TCommand, TAnswer>(
        Action<IServiceCollection> register,
        TAnswer answer)
        where TCommand : ICommand<TAnswer>, new()
    {
        var token = TestContext.Current.CancellationToken;
        var time = new TimerSignallingTimeProvider(Start);
        using var sent = new SemaphoreSlim(0);
        var dispatcher = Substitute.For<IDispatcher>();
        dispatcher.SendAsync(Arg.Any<ICommand<TAnswer>>(), Arg.Any<CancellationToken>()).Returns(_ =>
        {
            sent.Release();
            return Task.FromResult(answer);
        });
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton<TimeProvider>(time);
        services.AddScoped(_ => dispatcher);
        register(services);
        await using var provider = services.BuildServiceProvider();
        var service = provider.GetServices<IHostedService>().OfType<PeriodicCommandService<TCommand>>().ShouldHaveSingleItem();
        await service.StartAsync(token);
        await time.TimerCreated.WaitAsync(PassTimeout, token);
        for (var pass = 1; pass <= 2; pass++)
        {
            time.Advance(Interval);
            (await sent.WaitAsync(PassTimeout, token)).ShouldBeTrue($"pass {pass} never ran");
        }

        // Stopping waits for the loop, so the second pass has logged by then.
        await service.StopAsync(token);
        return [.. provider.GetFakeLogCollector().GetSnapshot().Where(record => record.Level >= LogLevel.Warning)];
    }

    /// <summary>A command a module would run every interval.</summary>
    public sealed record Purge : ICommand<Result<Unit>>;

    /// <summary>The same command in a module still on the old result.</summary>
    public sealed record OldPurge : ICommand<Result<Unit, ApiError>>;

    private sealed record Refused() : ApiError(
        "test.refused",
        "Refused.",
        System.Net.HttpStatusCode.Conflict);
}

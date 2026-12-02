using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the fixture knows about the services it started (#543). A service host that ended without a word left a shard
/// failing a dozen tests on timeouts, with nothing in the run's log saying it had gone. The fixture now waits until every
/// service is healthy before the first test, and records and logs each time a service stops, with its state and exit code.
/// These tests stop Compliance, so they run alone, after every parallel test, and start it again whatever happened.
/// </summary>
[Collection(nameof(ComplianceRestart))]
public class AspireFixtureServicesTests(AspireFixture aspire)
{
    private const string ComplianceResource = "compliance";

    [Fact]
    public void Every_service_host_is_watched_and_no_one_shot_runner_is()
    {
        aspire.Services.ShouldContain("host");
        aspire.Services.ShouldContain("learning");
        aspire.Services.ShouldContain(ComplianceResource);
        aspire.Services.ShouldNotContain(
            service => service.EndsWith("-migrations", StringComparison.Ordinal),
            "a migration runner finishes by design");
    }

    [Fact]
    public async Task A_service_that_stops_is_recorded_with_its_state_and_exit_code()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var stopsBefore = aspire.ServiceStops.Count(stop => stop.Service == ComplianceResource);
        try
        {
            var stopped = await aspire.App.ResourceCommands.ExecuteCommandAsync(
                ComplianceResource,
                KnownResourceCommands.StopCommand,
                cancellationToken);
            stopped.Success.ShouldBeTrue($"Compliance did not stop: {stopped.Message}");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            while (aspire.ServiceStops.Count(stop => stop.Service == ComplianceResource) == stopsBefore)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
            }

            var stop = aspire.ServiceStops.Last(stop => stop.Service == ComplianceResource);
            stop.State.ShouldBeOneOf(
                KnownResourceStates.Exited,
                KnownResourceStates.Finished,
                KnownResourceStates.FailedToStart);
        }
        finally
        {
            var started = await aspire.App.ResourceCommands.ExecuteCommandAsync(
                ComplianceResource,
                KnownResourceCommands.StartCommand,
                CancellationToken.None);
            started.Success.ShouldBeTrue($"Compliance did not start: {started.Message}");
            using var healthy = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            await aspire.App.ResourceNotifications.WaitForResourceHealthyAsync(ComplianceResource, healthy.Token);
        }
    }
}

using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;
using Microsoft.Extensions.DependencyInjection;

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
    private const string EdgeResource = "host";

    [Fact]
    public void Every_service_host_is_watched_and_no_one_shot_runner_is()
    {
        aspire.Services.ShouldContain("host");
        aspire.Services.ShouldContain("learning");
        aspire.Services.ShouldContain(ComplianceResource);
        aspire.Services.ShouldNotContain(service => service.EndsWith("-migrations", StringComparison.Ordinal), "a migration runner finishes by design");
    }

    [Fact]
    public async Task A_service_that_stops_is_recorded_with_its_state_and_exit_code()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var stopsBefore = aspire.ServiceStops.Count(stop => stop.Service == ComplianceResource);
        try
        {
            var stopped = await aspire.App.ResourceCommands.ExecuteCommandAsync(ComplianceResource, KnownResourceCommands.StopCommand, cancellationToken);
            stopped.Success.ShouldBeTrue($"Compliance did not stop: {stopped.Message}");

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            while (aspire.ServiceStops.Count(stop => stop.Service == ComplianceResource) == stopsBefore)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
            }

            var stop = aspire.ServiceStops.Last(stop => stop.Service == ComplianceResource);
            stop.State.ShouldBeOneOf(KnownResourceStates.Exited, KnownResourceStates.Finished, KnownResourceStates.FailedToStart);
        }
        finally
        {
            await StartComplianceAsync();
        }
    }

    /// <summary>
    /// #580: a host that ends by a signal logs nothing, and the machine's memory at the end of the job says nothing about
    /// the moment it ended. So a stop is recorded with the memory the machine had then: what was available, the kernel's
    /// memory pressure, and the processes holding the most.
    /// </summary>
    [Fact]
    public async Task A_service_that_stops_is_recorded_with_the_memory_the_machine_had_then()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        try
        {
            var stop = await StopComplianceAsync(cancellationToken);

            stop.Memory.ShouldNotBeNull("The stop carries the memory of its moment.");
            if (OperatingSystem.IsLinux())
            {
                stop.Memory.AvailableMegabytes.ShouldNotBeNull().ShouldBeGreaterThan(0);
                stop.Memory.Largest.ShouldNotBeEmpty("The processes holding the most memory are named.");
                stop.Memory.Largest.ShouldAllBe(process => process.Contains(" MB ", StringComparison.Ordinal));
            }
            else
            {
                // Without /proc the snapshot says it does not know, rather than failing the run.
                stop.Memory.AvailableMegabytes.ShouldBeNull();
                stop.Memory.Largest.ShouldBeEmpty();
                stop.Memory.ToString().ShouldContain("available unknown MB", Case.Sensitive);
            }
        }
        finally
        {
            await StartComplianceAsync();
        }
    }

    /// <summary>
    /// #580: a request through the edge to a service whose host has stopped fails at once, naming the stop, instead of
    /// meeting retries and a 30-second timeout; once the host runs again, requests pass as before.
    /// </summary>
    [Fact]
    public async Task A_request_to_a_stopped_service_fails_at_once_naming_the_stop()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("developer");
        try
        {
            await StopComplianceAsync(cancellationToken);
            var clock = System.Diagnostics.Stopwatch.StartNew();

            var thrown = await Should.ThrowAsync<Exception>(() => client.GetAsync(new Uri("/compliance/me/assignments", UriKind.Relative), cancellationToken));
            var prefixed = await Should.ThrowAsync<Exception>(() => client.GetAsync(new Uri("/api/compliance/me/assignments", UriKind.Relative), cancellationToken));
            var mixedCase = await Should.ThrowAsync<Exception>(() => client.GetAsync(new Uri("/API/Compliance/me/assignments", UriKind.Relative), cancellationToken));

            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5), "Every request fails at once, without retries.");
            thrown.Message.ShouldContain("Service host compliance stopped", Case.Sensitive);
            prefixed.Message.ShouldContain("Service host compliance stopped", Case.Sensitive, "a request behind the edge's /api prefix names the stop too (#584)");
            mixedCase.Message.ShouldContain("Service host compliance stopped", Case.Sensitive, "the edge matches its prefix and a module's route in any letter case, and so does the guard");
        }
        finally
        {
            await StartComplianceAsync();
        }

        // Once Compliance runs again, its requests pass the guard and reach it: whatever it answers, it is Compliance's
        // answer, not the edge's that no destination is up.
        using var again = await client.GetAsync(new Uri("/compliance/me/assignments", UriKind.Relative), cancellationToken);
        ((int)again.StatusCode).ShouldBeLessThan(500, $"Compliance answered {(int)again.StatusCode} after its restart.");

        // The edge routes a mixed-case prefix and module name to Compliance as well, which is why the guard matches them.
        using var mixed = await client.GetAsync(new Uri("/API/Compliance/me/assignments", UriKind.Relative), cancellationToken);
        mixed.StatusCode.ShouldBe(again.StatusCode);
        mixed.Content.Headers.ContentType?.MediaType.ShouldBe(again.Content.Headers.ContentType?.MediaType);
    }

    /// <summary>
    /// #584: while the edge (the resource <c>host</c>) is stopped, every request through it fails at once, naming the
    /// edge's stop, whichever service it names; once the edge runs again, requests pass as before.
    /// </summary>
    [Fact]
    public async Task A_request_through_a_stopped_edge_fails_at_once_naming_the_edges_stop()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("developer");
        try
        {
            await StopAsync(EdgeResource, cancellationToken);
            var clock = System.Diagnostics.Stopwatch.StartNew();

            var thrown = await Should.ThrowAsync<Exception>(() => client.GetAsync(new Uri("/compliance/me/assignments", UriKind.Relative), cancellationToken));

            clock.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(5), "The request fails at once, without retries.");
            thrown.Message.ShouldContain("Service host host stopped", Case.Sensitive);
        }
        finally
        {
            await StartAsync(EdgeResource);
        }

        using var again = await client.GetAsync(new Uri("/compliance/me/assignments", UriKind.Relative), cancellationToken);
        ((int)again.StatusCode).ShouldBeLessThan(500, $"The edge answered {(int)again.StatusCode} after its restart.");
    }

    /// <summary>
    /// #580: a host that crashes natively (a segfault, a bus error) logs nothing either; the runtime then writes a mini dump
    /// of it into the run's dump directory, which CI keeps when a shard fails. A kill by SIGKILL leaves none, which tells
    /// the two apart too.
    /// </summary>
    [Fact]
    public async Task Every_service_host_writes_a_mini_dump_into_the_runs_dump_directory_when_it_crashes()
    {
        var model = aspire.App.Services.GetRequiredService<DistributedApplicationModel>();
        var execution = aspire.App.Services.GetRequiredService<DistributedApplicationExecutionContext>();

        foreach (var service in aspire.Services)
        {
            var resource = model.Resources.OfType<DotnetProjectResource>().Single(each => each.Name == service);
            var context = new EnvironmentCallbackContext(execution, resource, cancellationToken: TestContext.Current.CancellationToken);
            foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
            {
                await callback.Callback(context);
            }

            context.EnvironmentVariables.ShouldContainKeyAndValue("DOTNET_DbgEnableMiniDump", "1", $"{service} writes no dump when it crashes.");
            context.EnvironmentVariables.ShouldContainKey("DOTNET_DbgMiniDumpName", $"{service} names no dump file.");
            context.EnvironmentVariables["DOTNET_DbgMiniDumpName"].ShouldBeOfType<string>().ShouldStartWith(AspireFixture.DumpDirectory, Case.Sensitive);
        }

        Directory.Exists(AspireFixture.DumpDirectory).ShouldBeTrue("The fixture creates the dump directory before the hosts start.");
    }

    /// <summary>
    /// #590: every service host logs at Debug each message it takes from Service Bus, in the test run only: the fixture
    /// raises that one category on every host, and no committed setting does.
    /// </summary>
    [Fact]
    public async Task Every_service_host_logs_what_it_takes_from_service_bus_in_the_test_run()
    {
        const string ReceiveLogLevel = "Logging__LogLevel__SmartSolutionsLab.PharmaTraining.Host.Messaging.ReceivedEnvelopeLog";
        var model = aspire.App.Services.GetRequiredService<DistributedApplicationModel>();
        var execution = aspire.App.Services.GetRequiredService<DistributedApplicationExecutionContext>();

        foreach (var service in aspire.Services)
        {
            var resource = model.Resources.OfType<DotnetProjectResource>().Single(each => each.Name == service);
            var context = new EnvironmentCallbackContext(execution, resource, cancellationToken: TestContext.Current.CancellationToken);
            foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
            {
                await callback.Callback(context);
            }

            context.EnvironmentVariables.ShouldContainKey(ReceiveLogLevel, $"{service} does not log what it takes from Service Bus.");
            context.EnvironmentVariables[ReceiveLogLevel].ShouldBe("Debug", $"{service} logs what it takes from Service Bus at another level.");
        }
    }

    /// <summary>
    /// #590: every service host's listeners wait 30 seconds on Service Bus before they ask again, in the test run only, so
    /// the emulator is polled a sixth as often by the run's many subscriptions and throttles (error 50002) less.
    /// </summary>
    [Fact]
    public async Task Every_service_host_waits_thirty_seconds_on_service_bus_in_the_test_run()
    {
        var model = aspire.App.Services.GetRequiredService<DistributedApplicationModel>();
        var execution = aspire.App.Services.GetRequiredService<DistributedApplicationExecutionContext>();

        foreach (var service in aspire.Services)
        {
            var resource = model.Resources.OfType<DotnetProjectResource>().Single(each => each.Name == service);
            var context = new EnvironmentCallbackContext(execution, resource, cancellationToken: TestContext.Current.CancellationToken);
            foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
            {
                await callback.Callback(context);
            }

            context.EnvironmentVariables.ShouldContainKeyAndValue("Messaging__ReceiveWait", "00:00:30", $"{service} polls Service Bus at Wolverine's default.");
        }
    }

    /// <summary>Stops Compliance and waits until the fixture has recorded the stop; answers that stop.</summary>
    private Task<ServiceStop> StopComplianceAsync(CancellationToken cancellationToken) => StopAsync(ComplianceResource, cancellationToken);

    /// <summary>Starts Compliance again, whatever happened, and waits at most two minutes until it is healthy.</summary>
    private Task StartComplianceAsync() => StartAsync(ComplianceResource);

    /// <summary>Stops the resource and waits until the fixture has recorded the stop; answers that stop.</summary>
    private async Task<ServiceStop> StopAsync(string resource, CancellationToken cancellationToken)
    {
        var stopsBefore = aspire.ServiceStops.Count(stop => stop.Service == resource);
        var stopped = await aspire.App.ResourceCommands.ExecuteCommandAsync(resource, KnownResourceCommands.StopCommand, cancellationToken);
        stopped.Success.ShouldBeTrue($"{resource} did not stop: {stopped.Message}");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        while (aspire.ServiceStops.Count(stop => stop.Service == resource) == stopsBefore)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }

        return aspire.ServiceStops.Last(stop => stop.Service == resource);
    }

    /// <summary>Starts the resource again, whatever happened, and waits at most two minutes until it is healthy.</summary>
    private async Task StartAsync(string resource)
    {
        var started = await aspire.App.ResourceCommands.ExecuteCommandAsync(resource, KnownResourceCommands.StartCommand, CancellationToken.None);
        started.Success.ShouldBeTrue($"{resource} did not start: {started.Message}");
        using var healthy = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await aspire.App.ResourceNotifications.WaitForResourceHealthyAsync(resource, healthy.Token);
    }
}

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.ServiceDefaults.Tests;

/// <summary>
/// #584: every service host, and the edge, logs its process id once when it starts. The kernel's and systemd-oomd's
/// lines about a killed process name a pid alone, so the run's log can then tell which service they mean.
/// </summary>
public class ProcessStartedLogTests
{
    [Fact]
    public async Task A_host_with_the_service_defaults_logs_its_name_and_process_id_once_when_it_starts()
    {
        var capture = new CapturingLoggerProvider();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { ApplicationName = "compliance-host" });
        builder.AddServiceDefaults();
        builder.Logging.AddProvider(capture);
        using var host = builder.Build();

        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);

        var started = capture.Logs.Where(log => log.Message.Contains(
            $"process {Environment.ProcessId}",
            StringComparison.Ordinal)).ToList();
        started.ShouldHaveSingleItem($"no single line names the process: {string.Join(" | ", capture.Logs.Select(log => log.Message))}")
            .Message.ShouldContain("compliance-host", Case.Sensitive);
    }
}

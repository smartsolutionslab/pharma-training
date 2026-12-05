using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SmartSolutionsLab.PharmaTraining.ServiceDefaults.Telemetry;

/// <summary>
/// Logs once, when the host starts, its application's name and its process id (#584). The kernel's and systemd-oomd's
/// lines about a killed process name a pid alone, and the orchestrator reports a kill and a stop alike, so this line is
/// what ties such a kill to a service in a run's log.
/// </summary>
public sealed partial class ProcessStartedLog(
    IHostEnvironment environment,
    ILogger<ProcessStartedLog> logger) : IHostedService
{
    private readonly IHostEnvironment environment = environment;
    private readonly ILogger<ProcessStartedLog> logger = logger;

    public Task StartAsync(CancellationToken cancellationToken)
    {
        Started(logger, environment.ApplicationName, Environment.ProcessId);
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "{Application} started as process {ProcessId}.")]
    private static partial void Started(
        ILogger logger,
        string application,
        int processId);
}

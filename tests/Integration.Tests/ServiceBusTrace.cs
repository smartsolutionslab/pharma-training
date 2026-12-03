namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// An opt-in trace of the services' Service Bus receive links for one test run (#596, spec §4.3). When
/// <c>PHARMA_SERVICE_BUS_TRACE</c> names a directory, every service host writes an EventPipe trace of the Service Bus SDK's
/// and the AMQP library's events at Verbose to <c>&lt;directory&gt;/&lt;service&gt;.nettrace</c>, streamed so a host killed at
/// the run's end still leaves a readable file, and logs Wolverine's transport at Debug; the emulator's log goes to
/// <c>&lt;directory&gt;/messaging.log</c>. These are the runtime's own variables, so nothing in <c>src</c> changes, and without
/// the variable nothing is traced.
/// </summary>
public static class ServiceBusTrace
{
    /// <summary>The variable, read from the test process, that names the directory to trace into.</summary>
    public const string Variable = "PHARMA_SERVICE_BUS_TRACE";

    /// <summary>
    /// The directory to trace into, made absolute against the test process's working directory, or <c>null</c> where the
    /// variable is unset or blank. Each host resolves a relative path against its own working directory, so a relative one
    /// would scatter the traces.
    /// </summary>
    public static string? Directory(string? variable) => string.IsNullOrWhiteSpace(variable) ? null : Path.GetFullPath(variable);

    /// <summary>The environment a service host is given to trace its receive links into <paramref name="directory"/>.</summary>
    public static IReadOnlyDictionary<string, string> EnvironmentFor(
        string service,
        string directory)
    {
        Ensure.That(service).IsNotNullOrWhiteSpace();
        Ensure.That(directory).IsNotNullOrWhiteSpace();

        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["DOTNET_EnableEventPipe"] = "1",
            ["DOTNET_EventPipeOutputPath"] = Path.Combine(directory, $"{service}.nettrace"),
            ["DOTNET_EventPipeOutputStreaming"] = "1",
            ["DOTNET_EventPipeConfig"] = "Azure-Messaging-ServiceBus:0xFFFFFFFFFFFFFFFF:5,Microsoft-Azure-Amqp:0xFFFFFFFFFFFFFFFF:5",
            ["Logging__LogLevel__Wolverine.AzureServiceBus"] = "Debug",
            ["Logging__LogLevel__Wolverine.Transports"] = "Debug",
        };
    }

    /// <summary>Where the emulator's log lines go, beside the traces.</summary>
    public static string MessagingLog(string directory) => Path.Combine(directory, "messaging.log");
}

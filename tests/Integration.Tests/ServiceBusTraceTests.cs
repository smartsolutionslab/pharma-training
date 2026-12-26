namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #596 (§4.3): with <c>PHARMA_SERVICE_BUS_TRACE</c> naming a directory, every service host of the run writes an EventPipe
/// trace of both Service Bus providers to a file of its own there and logs Wolverine's transport at Debug, so the trace
/// can tell a link detached with transfers in flight (H3) from the emulator counting a delivery it never transferred (H4).
/// The emulator's log goes beside the traces. Without the variable nothing is traced. Read from values alone; no app is
/// started.
/// </summary>
[Trait("Scope", "Platform")]
public class ServiceBusTraceTests
{
    private const string TraceDirectory = "/tmp/service-bus-trace";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Without_the_variable_no_service_is_traced(string? variable)
    {
        ServiceBusTrace.Directory(variable).ShouldBeNull();
    }

    [Fact]
    public void A_relative_directory_is_made_absolute_so_every_host_writes_to_the_same_place()
    {
        ServiceBusTrace.Directory("traces").ShouldBe(Path.GetFullPath("traces"));
    }

    [Fact]
    public void With_the_variable_the_trace_goes_to_the_directory_it_names()
    {
        ServiceBusTrace.Directory(TraceDirectory).ShouldBe(TraceDirectory);
    }

    [Fact]
    public void With_the_variable_each_service_writes_its_own_trace_file()
    {
        var learning = ServiceBusTrace.EnvironmentFor("learning", TraceDirectory);
        var catalog = ServiceBusTrace.EnvironmentFor("catalog", TraceDirectory);

        learning["DOTNET_EnableEventPipe"].ShouldBe("1");
        learning["DOTNET_EventPipeOutputPath"].ShouldBe(Path.Combine(TraceDirectory, "learning.nettrace"));
        catalog["DOTNET_EventPipeOutputPath"].ShouldBe(Path.Combine(TraceDirectory, "catalog.nettrace"));
    }

    [Fact]
    public void The_trace_is_streamed_so_a_killed_host_leaves_a_readable_file()
    {
        var environment = ServiceBusTrace.EnvironmentFor("learning", TraceDirectory);

        environment["DOTNET_EventPipeOutputStreaming"].ShouldBe("1");
    }

    [Fact]
    public void The_trace_enables_both_Service_Bus_providers_at_Verbose()
    {
        var environment = ServiceBusTrace.EnvironmentFor("learning", TraceDirectory);

        environment["DOTNET_EventPipeConfig"].ShouldBe(
            "Azure-Messaging-ServiceBus:0xFFFFFFFFFFFFFFFF:5,Microsoft-Azure-Amqp:0xFFFFFFFFFFFFFFFF:5");
    }

    [Fact]
    public void The_trace_raises_Wolverines_transport_categories_to_Debug()
    {
        var environment = ServiceBusTrace.EnvironmentFor("learning", TraceDirectory);

        environment["Logging__LogLevel__Wolverine.AzureServiceBus"].ShouldBe("Debug");
        environment["Logging__LogLevel__Wolverine.Transports"].ShouldBe("Debug");
    }

    [Fact]
    public void The_trace_sets_nothing_beyond_what_the_spec_lists()
    {
        var environment = ServiceBusTrace.EnvironmentFor("learning", TraceDirectory);
        string[] expected =
        [
            "DOTNET_EnableEventPipe",
            "DOTNET_EventPipeConfig",
            "DOTNET_EventPipeOutputPath",
            "DOTNET_EventPipeOutputStreaming",
            "Logging__LogLevel__Wolverine.AzureServiceBus",
            "Logging__LogLevel__Wolverine.Transports",
        ];

        environment.Keys.OrderBy(key => key, StringComparer.Ordinal).ShouldBe(expected);
    }

    [Fact]
    public void The_emulators_log_goes_beside_the_traces()
    {
        ServiceBusTrace.MessagingLog(TraceDirectory).ShouldBe(Path.Combine(TraceDirectory, "messaging.log"));
    }
}

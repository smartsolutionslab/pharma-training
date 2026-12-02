using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;

namespace Aspire.Hosting;

/// <summary>Messaging's namespace (<see cref="Messaging"/>), which every service waits for and is given the address of.</summary>
public sealed class MessagingBroker
{
    internal MessagingBroker(IResourceBuilder<AzureServiceBusResource> resource) => Resource = resource;

    /// <summary>The Service Bus namespace, or in run mode the emulator.</summary>
    public IResourceBuilder<AzureServiceBusResource> Resource { get; }
}

using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Azure.Provisioning;
using Azure.Provisioning.ServiceBus;

namespace Aspire.Hosting;

/// <summary>
/// Messaging on Azure Service Bus (docs/adr/0053, #532): Aspire's emulator in run mode, a Standard namespace without local
/// (SAS) authentication once published, as Aspire writes it. Every integration event a module publishes has a topic, named
/// after the event's full name in lower case as Wolverine names it, and every module that consumes it a subscription of
/// its own, named after the module, both from <see cref="MessagingTopology"/>: nothing lists a module, and the integration
/// tests meet the entities Azure will have. The services create none (Wolverine's provisioning stays off), so no service
/// holds the Manage right, and none is given a management address. Published, a service's identity may send to the topics of its own module's events (Azure Service
/// Bus Data Sender, scoped to each topic) and receive from its own subscriptions (Data Receiver, scoped to each), and
/// nothing else; the namespace grants no app a role of its own. The pieces fabric's azure-service-bus pack writes (the
/// emulator, <c>Messaging__Subscription</c>) are written as the pack writes them; its management address and Wolverine's
/// provisioning are left out on purpose (docs/adr/0053).
/// </summary>
public static class Messaging
{
    private const string Name = "messaging";

    private const string NamespaceNameParameter = "messaging_outputs_name";

    // The emulator and the SQL Server it keeps its entities in, as Aspire 17 runs them, by their digests so every machine
    // runs the same and a tag pushed again cannot change it (as RabbitMQ's were, #445). Aspire's default SQL Server tag,
    // 2022-latest, moves with every update; 2022-CU27-GDR2-ubuntu-22.04 is what it named on 2026-12-05, after MCR withdrew
    // 2022-CU28-ubuntu-22.04 and its digest, which then answered 404 (#620). To move either, take the new tag's digest
    // (docker buildx imagetools inspect mcr.microsoft.com/<image>:<tag>) and name both here.
    private const string EmulatorTag = "2.0.1";

    private const string EmulatorDigest = "5a96d893b245031740f7d46e0fe5ff282d24b78c4b7d761dd57590f3f010a9b3";

    private const string SqlServerTag = "2022-CU27-GDR2-ubuntu-22.04";

    private const string SqlServerDigest = "11927f5edc5122658e90b3a80ee36e8aef779310bf771415c1d89271859c73fd";

    // Azure's built-in roles, by id.
    private const string DataSenderRoleId = "69a216fc-b8fb-44d8-bc22-1f3c2cd27a39";

    private const string DataReceiverRoleId = "4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0";

    // In run mode, the subscription of a topic no module consumes yet, which the emulator requires and no one reads.
    private const string Unconsumed = "unconsumed";

    private static readonly TimeSpan UnconsumedLifetime = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How often a subscription delivers a message before it dead-letters it natively. Wolverine's system queues are off,
    /// so a requeue's copy, sent to the topic, is refused in Azure, where the consumer may not send there: the message
    /// stays locked until the lock lapses and is delivered again. Twenty deliveries at the default lock of a minute ride
    /// out a short outage of the service's inbox database (docs/adr/0053). The emulator takes at most ten, its own limit,
    /// which run mode and the integration tests use.
    /// </summary>
    private const int MostDeliveries = 20;

    private const int MostDeliveriesOfTheEmulator = 10;

    // An Aspire resource name: letters, digits and hyphens, at most 64 characters.
    private const int MaximumResourceNameLength = 64;

    extension(IDistributedApplicationBuilder builder)
    {
        public MessagingBroker AddMessaging()
        {
            ArgumentNullException.ThrowIfNull(builder);

            // No app is granted Aspire's default role on the namespace (Data Owner): each service gets its own, per topic and
            // per subscription, below.
            var messaging = builder.AddAzureServiceBus(Name).ClearDefaultRoleAssignments();
            if (builder.ExecutionContext.IsRunMode)
            {
                messaging.RunAsEmulator(emulator => emulator
                    .WithImageTag(EmulatorTag)
                    .WithImageSHA256(EmulatorDigest)
                    .WithSqlServer(sqlServer => sqlServer.WithImageTag(SqlServerTag).WithImageSHA256(SqlServerDigest)));
            }

            var modules = builder.ServiceHosts().Select(service => service.Module).Order(StringComparer.Ordinal).ToList();
            var topics = new SortedDictionary<string, IResourceBuilder<AzureServiceBusTopicResource>>(StringComparer.Ordinal);
            foreach (var @event in modules.SelectMany(module => MessagingTopology.Of(module).Published).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                topics.Add(
                    @event,
                    messaging.AddServiceBusTopic(ResourceName([.. EventSegments(@event)]), Topic(@event)));
            }

            var consumedTopics = new HashSet<string>(StringComparer.Ordinal);
            foreach (var module in modules)
            {
                foreach (var @event in MessagingTopology.Of(module).Consumed)
                {
                    if (!topics.TryGetValue(@event, out var topic))
                    {
                        throw new InvalidOperationException($"The module '{module}' consumes {@event}, which no service host publishes; there is no topic to subscribe to (docs/adr/0053).");
                    }

                    topic.AddServiceBusSubscription(
                        ResourceName([module, .. EventSegments(@event)]),
                        Subscription(module))
                        .WithProperties(subscription => subscription.MaxDeliveryCount = builder.ExecutionContext.IsRunMode ? MostDeliveriesOfTheEmulator : MostDeliveries);
                    consumedTopics.Add(@event);
                }
            }

            // The emulator refuses to start with a topic nobody subscribes to, which Azure takes: an event no other module
            // consumes yet gets, in run mode alone, a subscription that keeps what it receives for a few minutes and is read by
            // no one (docs/adr/0053).
            if (builder.ExecutionContext.IsRunMode)
            {
                foreach (var (@event, topic) in topics.Where(topic => !consumedTopics.Contains(topic.Key)))
                {
                    topic.AddServiceBusSubscription(ResourceName([.. EventSegments(@event), Unconsumed]), Unconsumed)
                        .WithProperties(subscription => subscription.DefaultMessageTimeToLive = UnconsumedLifetime);
                }
            }

            return new MessagingBroker(messaging);
        }
    }

    extension<T>(IResourceBuilder<T> service)
        where T : IResourceWithEnvironment, IResourceWithWaitSupport, IComputeResource
    {
        /// <summary>
        /// Messaging's connection string, <c>messaging</c>, and the service's own subscription, <c>Messaging__Subscription</c>
        /// (the module's name), for a service that waits for it. No service is given a management address, in either mode: it
        /// creates and checks no entity, so the emulator shows a management request as the failure Azure would. Published,
        /// the connection string is the namespace's address alone, and the service's identity is granted what its module
        /// sends and receives (docs/adr/0053).
        /// </summary>
        public IResourceBuilder<T> WithMessaging(
            MessagingBroker broker,
            string module)
        {
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(broker);
            ArgumentException.ThrowIfNullOrWhiteSpace(module);

            service.WithEnvironment($"ConnectionStrings__{Name}", broker.Resource.Resource.ConnectionStringExpression)
                .WithEnvironment("Messaging__Subscription", module)
                .WaitFor(broker.Resource);
            if (!service.ApplicationBuilder.ExecutionContext.IsPublishMode) return service;

            var (consumed, published) = MessagingTopology.Of(module);
            if (consumed.Count == 0 && published.Count == 0) return service;

            var identity = service.IdentityOf();
            service.ApplicationBuilder.AddAzureInfrastructure(
                $"{service.Resource.Name}-roles-{Name}",
                infrastructure => Grant(infrastructure, module, consumed, published))
                .WithParameter(RoleAssignments.PrincipalId, identity.PrincipalId)
                .WithParameter(NamespaceNameParameter, broker.Resource.Resource.NameOutputReference);
            return service;
        }
    }

    /// <summary>The topic of an integration event: its full name in lower case, as Wolverine names it (docs/adr/0053).</summary>
    public static string Topic(string @event)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(@event);
        return @event.ToLowerInvariant();
    }

    /// <summary>A module's subscription to each topic it consumes: the module's name in lower case, as Wolverine names it.</summary>
    public static string Subscription(string module)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(module);
        return module.ToLowerInvariant();
    }

    /// <summary>Data Sender on each topic the module publishes to, Data Receiver on each of its subscriptions, and no more.</summary>
    private static void Grant(
        AzureResourceInfrastructure infrastructure,
        string module,
        IReadOnlyList<string> consumed,
        IReadOnlyList<string> published)
    {
        var principalId = new ProvisioningParameter(RoleAssignments.PrincipalId, typeof(string));
        var namespaceName = new ProvisioningParameter(NamespaceNameParameter, typeof(string));
        infrastructure.Add(principalId);
        infrastructure.Add(namespaceName);

        var serviceBus = ServiceBusNamespace.FromExisting(Name);
        serviceBus.Name = namespaceName;
        infrastructure.Add(serviceBus);

        for (var index = 0; index < published.Count; index++)
        {
            var topic = ServiceBusTopic.FromExisting($"published{index}");
            topic.Name = Topic(published[index]);
            topic.Parent = serviceBus;
            infrastructure.Add(topic);
            infrastructure.Add(RoleAssignments.Grant(
                topic,
                topic.Id,
                "ServiceBusDataSender",
                DataSenderRoleId,
                principalId));
        }

        for (var index = 0; index < consumed.Count; index++)
        {
            var topic = ServiceBusTopic.FromExisting($"consumed{index}");
            topic.Name = Topic(consumed[index]);
            topic.Parent = serviceBus;
            var subscription = ServiceBusSubscription.FromExisting($"subscription{index}");
            subscription.Name = Subscription(module);
            subscription.Parent = topic;
            infrastructure.Add(topic);
            infrastructure.Add(subscription);
            infrastructure.Add(RoleAssignments.Grant(
                subscription,
                subscription.Id,
                "ServiceBusDataReceiver",
                DataReceiverRoleId,
                principalId));
        }
    }

    /// <summary>The module and the event's name of <c>…Contracts.&lt;Module&gt;.&lt;Event&gt;</c>.</summary>
    private static string[] EventSegments(string @event)
    {
        var segments = @event.Split('.');
        return [segments[^2], segments[^1]];
    }

    /// <summary>An Aspire resource name of the segments, in lower case, joined by hyphens.</summary>
    private static string ResourceName(string[] segments)
    {
        var name = string.Join('-', segments).ToLowerInvariant();
        return name.Length <= MaximumResourceNameLength
            ? name
            : throw new InvalidOperationException($"The messaging resource name '{name}' is longer than {MaximumResourceNameLength} characters; shorten the module's or the event's name (docs/adr/0053).");
    }
}

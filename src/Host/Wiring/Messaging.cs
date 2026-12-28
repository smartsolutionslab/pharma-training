using System.Reflection;
using JasperFx.CodeGeneration;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Host.Messaging;
using Wolverine;
using Wolverine.EntityFrameworkCore;
using Wolverine.ErrorHandling;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using Wolverine.AzureServiceBus;

namespace Microsoft.Extensions.DependencyInjection;

public static class Messaging
{
    private static readonly HashSet<string> HandlerMethodNames = new(
        ["Handle", "HandleAsync", "Consume", "ConsumeAsync"],
        StringComparer.Ordinal);

    extension(IServiceCollection services)
    {
        /// <summary>Wolverine with a durable outbox and inbox in the project's database, Azure Service Bus as transport, and every module's consumers.</summary>
        public IServiceCollection AddMessaging(
            IConfiguration configuration,
            IReadOnlyList<IModule> modules)
        {
            Ensure.That(configuration).IsNotNull();
            Ensure.That(modules).IsNotNull();

            var database = configuration.GetConnectionString("database")
                ?? throw new InvalidOperationException("Connection string 'database' is missing; Aspire provides it.");
            var broker = configuration.GetConnectionString("messaging")
                ?? throw new InvalidOperationException("Connection string 'messaging' is missing; Aspire provides it.");

            // Every service subscribes to the topic of each event it consumes, under a subscription the AppHost names after its
            // module: services that shared one subscription would compete for it, and an event would reach only one of them
            // (docs/adr/0053).
            var subscription = configuration["Messaging:Subscription"]
                ?? throw new InvalidOperationException("Messaging:Subscription is missing; the AppHost names the service's subscription after its module.");

            // Keyless everywhere but the emulator (docs/adr/0053): a key for a real namespace would work for as long as its local
            // authentication is on, so the host refuses it rather than relying on the namespace to.
            if (IsConnectionString(broker) && !IsEmulator(broker))
            {
                throw new InvalidOperationException("Connection string 'messaging' carries a key for a namespace; only the emulator's may (UseDevelopmentEmulator=true). Published, a service is given the namespace's address and reaches it under its own managed identity (docs/adr/0053).");
            }

            // The purge of a person's stored messages (#115) runs over the service's own database, on the host's one data source.
            services.AddSingleton<IPersonalMessagePurge>(_ => new PersonalMessagePurge(DatabaseDataSource.For(database)));

            var development = string.Equals(
                configuration[HostDefaults.EnvironmentKey],
                Environments.Development,
                StringComparison.OrdinalIgnoreCase);

            services.AddWolverine(options =>
            {
                // The host's own assembly, which holds the code below. Unset, it is the first one that registered
                // Wolverine or a library of its family: BuildingBlocks, with an event store on Marten.
                options.ApplicationAssembly = typeof(Messaging).Assembly;

                // In development the handler code is generated as the host starts. Anywhere else the host runs the code
                // .github/scripts/codegen.sh wrote into Internal/Generated, which is committed, and compiles nothing
                // (see docs/adr).
                if (development)
                {
                    options.UseRuntimeCompilation();
                    options.CodeGeneration.TypeLoadMode = TypeLoadMode.Dynamic;
                }
                else
                {
                    options.CodeGeneration.TypeLoadMode = TypeLoadMode.Static;
                }

                // The storage the MigrationRunner built as the administrator, with this same configuration (docs/adr/0005).
                // Published, the service logs in as its module's role, which holds no CREATE on the database: the check at
                // start-up finds the storage complete and changes nothing, and a missing table fails the start.
                options.PersistModuleMessages(database);
                options.UseEntityFrameworkCoreTransactions();
                options.Policies.UseDurableOutboxOnAllSendingEndpoints();
                options.Policies.UseDurableInboxOnAllListeners();
                // An event a module of this host consumes goes to a local queue, not the broker (see docs/adr); durable, it is
                // stored with the publishing module's changes and its retries are scheduled in the inbox, so a restart keeps it.
                options.Policies.UseDurableLocalQueues();
                // An event that did not arrive through its own topic is refused before any consumer runs, and dead-lettered at
                // once: trying it again cannot change where it came from (docs/adr/0053). This rule comes first, so the retries
                // below never apply to it.
                options.Policies.AddMiddleware(typeof(PublisherCheck));
                // A message whose type no handler has is dead-lettered rather than discarded, so an operator sees it.
                options.UnknownMessageBehavior = UnknownMessageBehavior.DeadLetterQueue;
                options.OnException<ForgedPublisherException>().MoveToErrorQueue();
                // A failure that says retrying cannot succeed (an exception implementing IPermanentMessageFailure) is
                // dead-lettered on its first attempt. Wolverine takes the first rule that matches, so this one comes before the
                // retries below (docs/adr/0004).
                options.OnException(failure => failure is IPermanentMessageFailure).MoveToErrorQueue();
                // A consumer that throws is tried again, the wait doubling from 1 second, before its message is dead-lettered
                // (seven attempts, about a minute; see docs/adr). The retry is scheduled in the durable inbox, so the
                // listener delivers other messages meanwhile. Each attempt is cancelled after Wolverine's default of 60 seconds,
                // or after the consumer's own [ConsumerTimeout] (UseConsumerTimeouts below; docs/adr/0002).
                options.OnAnyException().ScheduleRetry(
                    TimeSpan.FromSeconds(1),
                    TimeSpan.FromSeconds(2),
                    TimeSpan.FromSeconds(4),
                    TimeSpan.FromSeconds(8),
                    TimeSpan.FromSeconds(16),
                    TimeSpan.FromSeconds(32));
                // A message given up on is dead-lettered in the wolverine_dead_letters table, where it is replayed from, and not
                // in a subscription's dead-letter sub-queue: every listener has the durable inbox, so a message is stored and
                // completed on Service Bus before any consumer runs (docs/adr/0053).
                // An event a module of this host both publishes and consumes stays off Service Bus: no topic, no sender and no
                // subscription, so nothing from Service Bus reaches the local consumer (docs/adr/0004). A message of that type
                // that still arrives came through another event's topic, which PublisherCheck refuses (docs/adr/0053).
                // Every topic and subscription is declared by the AppHost; the service creates and checks none, and makes no
                // management request at all: published, its identity may only send to its own events' topics and receive from
                // its own subscriptions. Wolverine's system queues (request/reply, control) are off for the same reason, and no
                // service asks another for a reply over Service Bus.
                var local = LocalMessageTypes(modules);
                var serviceBus = IsConnectionString(broker)
                    ? options.UseAzureServiceBus(broker)
                    : options.UseAzureServiceBus(
                        FullyQualifiedNamespace(broker),
                        ServiceIdentity.Credential(
                            configuration,
                            $"Connection string 'messaging' names the namespace {broker} without a key, and AZURE_CLIENT_ID names no managed identity to reach it with. Published, the AppHost gives every service the client id of its own identity (docs/adr/0053)."));
                // Each listener prefetches one receive batch, Wolverine's 20 (#596). With prefetch 0, a message the broker sends
                // onto the credit a partial batch left open arrives while no receive call waits, and the SDK releases it; the
                // emulator held some of those for their whole lock (60 s) before delivering them again. With a prefetch the link
                // keeps them for the next receive. Up to 20 messages per subscription then sit locked in a replica's cache, and
                // a stopping listener releases them when it closes its link.
                serviceBus.PrefetchCount(20);
                serviceBus.SystemQueuesAreEnabled(false)
                    .UseTopicAndSubscriptionConventionalRouting(convention => convention
                        .TopicNameForSender(EventTopics.Of)
                        .TopicNameForListener(EventTopics.Of)
                        .SubscriptionNameForListener(_ => subscription)
                        .ExcludeTypes(local.Contains)
                        .ConfigureListeners((listener, _) => listener
                            .TopicIsExternallyOwned()
                            // The mapping is the one point every message from Service Bus passes before the inbox stores it, so
                            // the receive log wraps it there: at Debug, which only the integration tests turn on, it names each
                            // envelope a listener takes (#590).
                            .UseInterop((runtime, endpoint) => new ReceivedEnvelopeLog(
                                new IncomingEnvelopeGuard(new Wolverine.AzureServiceBus.Internal.AzureServiceBusEnvelopeMapper(
                                    endpoint,
                                    runtime)),
                                endpoint.Uri,
                                runtime.LoggerFactory.CreateLogger<ReceivedEnvelopeLog>(),
                                runtime.Services.GetRequiredService<TimeProvider>()))));

                options.Discovery.DisableConventionalDiscovery();
                options.Discovery.CustomizeHandlerDiscovery(query => query.Includes.WithNameSuffix("Consumer"));
                foreach (var module in modules)
                {
                    options.Discovery.IncludeAssembly(ModuleAssemblies.Of(module, "Application"));
                }
                // Made by a factory, so a consumer takes it from the container rather than Wolverine building it.
                options.CodeGeneration.AlwaysUseServiceLocationFor<IPersonalMessagePurge>();

                // Every consumer run writes the use case's entry and Activity; requests keep the dispatcher's.
                options.LogConsumers();
                options.ResolveDispatcherFromScope()
                    .ResolveModuleServicesFromScope(modules)
                    .UseConsumerTimeouts();
            });

            return services;
        }
    }

    /// <summary>
    /// The message types a module of this host both publishes and consumes: those its modules' <c>*Consumer</c> classes
    /// handle (the handlers Wolverine discovers below) whose contract lives in the Contracts namespace of one of the
    /// host's modules (<c>src/Contracts/&lt;Module&gt;/</c>), which is where a module's integration events are declared.
    /// </summary>
    private static HashSet<Type> LocalMessageTypes(IReadOnlyList<IModule> modules)
    {
        var contracts = modules
            .Select(module => $"{typeof(IntegrationEvent).Namespace}.{ModuleNameOf(module)}")
            .ToHashSet(StringComparer.Ordinal);
        return [.. modules
            .SelectMany(module => ModuleAssemblies.Of(module, "Application").GetExportedTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.Name.EndsWith(
                "Consumer",
                StringComparison.Ordinal))
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(method => HandlerMethodNames.Contains(method.Name) && method.GetParameters().Length > 0)
            .Select(method => method.GetParameters()[0].ParameterType)
            .Where(message => message.Namespace is { } name && contracts.Contains(name))];
    }

    /// <summary>
    /// A connection string with a key, the emulator's in run mode, as opposed to the namespace's address alone, which a
    /// published service is given and reaches under its own identity.
    /// </summary>
    private static bool IsConnectionString(string broker) => broker.Contains(
        "Endpoint=",
        StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The emulator's connection string: marked <c>UseDevelopmentEmulator=true</c>, as Aspire marks it, and naming an endpoint
    /// on this machine. The mark alone would let a real namespace's key through, and the SDK then talks to it without TLS.
    /// </summary>
    private static bool IsEmulator(string broker)
    {
        var parts = broker.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var marked = parts.Any(part => string.Equals(
            part,
            "UseDevelopmentEmulator=true",
            StringComparison.OrdinalIgnoreCase));
        var endpoint = parts.FirstOrDefault(part => part.StartsWith(
            "Endpoint=",
            StringComparison.OrdinalIgnoreCase))?["Endpoint=".Length..];
        return marked
            && Uri.TryCreate(endpoint, UriKind.Absolute, out var address)
            && (address.IsLoopback || string.Equals(address.Host, "localhost", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The namespace's host, <c>&lt;name&gt;.servicebus.windows.net</c>, of the address Aspire publishes.</summary>
    private static string FullyQualifiedNamespace(string broker) =>
        Uri.TryCreate(broker, UriKind.Absolute, out var address) ? address.Host : broker.Trim().TrimEnd('/');

    /// <summary>The module's name as its assemblies carry it: <c>Organisation</c> of <c>….Modules.Organisation.Api</c>.</summary>
    private static string ModuleNameOf(IModule module)
    {
        var assembly = module.GetType().Assembly.GetName().Name
            ?? throw new InvalidOperationException($"The assembly of {module.GetType()} has no name.");
        var segments = assembly.Split('.');
        return segments[^2];
    }
}

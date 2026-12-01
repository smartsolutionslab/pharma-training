using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Testing;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Messaging runs on Azure Service Bus (docs/adr/0053, #532): the emulator in run mode, a Standard namespace without local
/// (SAS) authentication once published. Each integration event has a topic, named after the event's full name in lower
/// case as Wolverine names it, and each module that consumes it a subscription of its own, named after the module; both
/// come from <see cref="MessagingTopology"/>, so nothing lists a module. Published, a service's identity may send to the
/// topics of its own module's events and receive from its own subscriptions, and nothing else: no namespace-wide role, no
/// key, no password.
/// </summary>
public class AppHostServiceBusTests
{
    private const string Messaging = "messaging";

    // The run-mode model, named as a theory case beside the deployments.
    private const string RunMode = "run";

    // Azure's built-in roles, by id: Azure Service Bus Data Sender, Data Receiver and Data Owner.
    private const string DataSender = "69a216fc-b8fb-44d8-bc22-1f3c2cd27a39";

    private const string DataReceiver = "4f6d3b9b-027b-4f4c-9142-0e5a2a2247e0";

    private const string DataOwner = "090c5cfd-751d-490a-894a-3ce6f1109419";

    public static TheoryData<string> EveryMode { get; } = [RunMode, PublishedAppHost.Staging, PublishedAppHost.Production];

    public static TheoryData<string> EveryDeployment { get; } = [PublishedAppHost.Staging, PublishedAppHost.Production];

    [Fact]
    public async Task Run_mode_runs_the_service_bus_emulator_and_no_rabbitmq()
    {
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(TestContext.Current.CancellationToken);

        var messaging = builder.Resources.OfType<AzureServiceBusResource>().ShouldHaveSingleItem();

        messaging.Name.ShouldBe(Messaging);
        messaging.IsEmulator.ShouldBeTrue("In run mode messaging is Aspire's Service Bus emulator (docs/adr/0053).");
        builder.Resources.ShouldNotContain(resource => resource.GetType().Name.Contains("RabbitMQ", StringComparison.Ordinal), "RabbitMQ is still in the run-mode model.");
    }

    [Theory]
    [MemberData(nameof(EveryDeployment))]
    public async Task Published_messaging_is_a_service_bus_namespace_and_no_broker_container(string environment)
    {
        await using var builder = await PublishedAppHost.ModelAsync(environment, TestContext.Current.CancellationToken);

        var messaging = builder.Resources.OfType<AzureServiceBusResource>().ShouldHaveSingleItem();

        messaging.Name.ShouldBe(Messaging);
        messaging.IsEmulator.ShouldBeFalse("Published, messaging is a Service Bus namespace, not the emulator.");
        builder.Resources.OfType<ContainerResource>().Select(resource => resource.Name).ShouldNotContain(Messaging, "Published, a broker container still runs.");
        builder.Resources.ShouldNotContain(resource => resource.GetType().Name.Contains("RabbitMQ", StringComparison.Ordinal), $"RabbitMQ is still in the {environment} model.");
    }

    [Theory]
    [MemberData(nameof(EveryMode))]
    public async Task Every_published_event_has_a_topic_and_every_consuming_module_a_subscription_of_its_own(string environment)
    {
        await using var builder = await ModelAsync(environment);
        var modules = PublishedAppHost.Services(builder).Select(service => service.Name).ToList();
        modules.ShouldNotBeEmpty();

        var expectedTopics = modules.SelectMany(module => MessagingTopology.Of(module).Published).Select(Topic).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var consumed = modules.SelectMany(module => MessagingTopology.Of(module).Consumed).Select(Topic).ToHashSet(StringComparer.Ordinal);
        // The emulator refuses a topic nobody subscribes to: in run mode alone, each such topic has one that no one reads.
        var unconsumed = environment == RunMode ? expectedTopics.Where(topic => !consumed.Contains(topic)).Select(topic => $"{topic}/unconsumed") : [];
        var expectedSubscriptions = modules
            .SelectMany(module => MessagingTopology.Of(module).Consumed.Select(@event => $"{Topic(@event)}/{module.ToLowerInvariant()}"))
            .Concat(unconsumed)
            .Order(StringComparer.Ordinal)
            .ToList();
        var topics = builder.Resources.OfType<AzureServiceBusTopicResource>().Select(topic => topic.TopicName).Order(StringComparer.Ordinal).ToList();
        var subscriptions = builder.Resources.OfType<AzureServiceBusSubscriptionResource>()
            .Select(subscription => $"{subscription.Parent.TopicName}/{subscription.SubscriptionName}")
            .Order(StringComparer.Ordinal)
            .ToList();

        expectedTopics.ShouldNotBeEmpty();
        expectedSubscriptions.ShouldNotBeEmpty();
        topics.ShouldBe(expectedTopics, $"Every event a module publishes needs its topic, and no other topic may exist. Topics: {string.Join(", ", topics)}");
        subscriptions.ShouldBe(expectedSubscriptions, $"Every module needs a subscription of its own to each event it consumes, and no other. Subscriptions: {string.Join(", ", subscriptions)}");
    }

    // The emulator holds at most 50 queues and topics together (docs/adr/0053); with one topic per event, the project
    // must not outgrow it, or the integration tests stop starting.
    [Fact]
    public async Task The_emulator_holds_every_topic()
    {
        await using var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(TestContext.Current.CancellationToken);

        builder.Resources.OfType<AzureServiceBusTopicResource>().Count().ShouldBeLessThanOrEqualTo(50, "The Service Bus emulator holds at most 50 queues and topics.");
    }

    [Theory]
    [MemberData(nameof(EveryMode))]
    public async Task Every_service_is_told_its_subscription_and_holds_no_broker_user_or_password(string environment)
    {
        await using var builder = await ModelAsync(environment);

        foreach (var service in PublishedAppHost.Services(builder))
        {
            var variables = await EnvironmentAsync(builder, service);

            variables.ShouldContainKey("Messaging__Subscription", $"{service.Name} is not told its subscription.");
            Text(variables["Messaging__Subscription"]).ShouldBe(service.Name, $"{service.Name}'s subscription is not named after its module.");
            variables.ShouldContainKey($"ConnectionStrings__{Messaging}", $"{service.Name} is not given messaging's connection string.");
            variables[$"ConnectionStrings__{Messaging}"].ShouldNotBeAssignableTo<IAzureKeyVaultSecretReference>($"{service.Name} reads messaging from the Key Vault; with Entra ID alone there is no secret to keep.");
            variables.Keys.ShouldNotContain(key => key.StartsWith("Messaging__Queue", StringComparison.Ordinal) || key.StartsWith("Messaging__Publishers", StringComparison.Ordinal), $"{service.Name} is still told RabbitMQ's queue or publishers.");
        }

        builder.Resources.OfType<ParameterResource>().Select(parameter => parameter.Name)
            .ShouldNotContain(name => name.StartsWith($"{Messaging}-", StringComparison.Ordinal), "A messaging user, password or key is still a parameter.");
    }

    // No service creates or checks an entity, so none is given a management address, not even the emulator's: a management
    // request then fails in the integration tests as it would in Azure, where no service holds the Manage right
    // (docs/adr/0053).
    [Theory]
    [MemberData(nameof(EveryMode))]
    public async Task No_service_is_given_a_management_address(string environment)
    {
        await using var builder = await ModelAsync(environment);

        foreach (var service in PublishedAppHost.Services(builder))
        {
            var variables = await EnvironmentAsync(builder, service);

            variables.ShouldNotContainKey($"ConnectionStrings__{Messaging}-management", $"{service.Name} is given a management address; no service may manage entities.");
        }
    }

    [Theory]
    [MemberData(nameof(EveryDeployment))]
    public async Task The_namespace_is_standard_and_refuses_keys(string environment)
    {
        var bicep = await PublishedAppHost.PublishAsync(environment, TestContext.Current.CancellationToken);

        var file = bicep.Files.Keys.SingleOrDefault(path => path == $"{Messaging}/{Messaging}.bicep");
        file.ShouldNotBeNull($"No module {Messaging}/{Messaging}.bicep: {string.Join(", ", bicep.Files.Keys)}");
        var text = bicep.Files[file];
        text.ShouldContain("Microsoft.ServiceBus/namespaces", Case.Sensitive);
        text.ShouldMatch(@"param sku string = 'Standard'", $"The {environment} namespace's sku is not Standard by default:\n{text}");
        text.ShouldMatch(@"sku:\s*\{\s*name:\s*sku", $"The {environment} namespace does not take its sku from that parameter:\n{text}");
        bicep.Files["main.bicep"].ShouldNotMatch(@"module messaging [^{]*\{[^}]*params:\s*\{[^}]*\bsku:", $"main.bicep gives the {environment} namespace a sku of its own.");
        text.ShouldMatch(@"disableLocalAuth:\s*true", $"The {environment} namespace takes keys (SAS):\n{text}");
    }

    [Theory]
    [MemberData(nameof(EveryDeployment))]
    public async Task Each_service_may_send_to_its_own_events_topics_and_receive_from_its_own_subscriptions_alone(string environment)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        List<string> modules;
        await using (var builder = await PublishedAppHost.ModelAsync(environment, cancellationToken))
        {
            modules = [.. PublishedAppHost.Services(builder).Select(service => service.Name)];
        }

        var bicep = await PublishedAppHost.PublishAsync(environment, cancellationToken);

        bicep.Files.Values.ShouldNotContain(text => text.Contains(DataOwner, StringComparison.OrdinalIgnoreCase), "Some identity holds Azure Service Bus Data Owner, which manages and reads everything in the namespace.");
        foreach (var module in modules)
        {
            var (consumed, published) = MessagingTopology.Of(module);
            var path = $"{module}-roles-{Messaging}/{module}-roles-{Messaging}.bicep";
            if (consumed.Count == 0 && published.Count == 0)
            {
                bicep.Files.ShouldNotContainKey(path, $"{module} neither sends nor receives, yet holds messaging roles.");
                continue;
            }

            bicep.Files.ShouldContainKey(path, $"{module} has no messaging roles module: {string.Join(", ", bicep.Files.Keys.Where(key => key.Contains("roles", StringComparison.Ordinal)))}");
            var roles = bicep.Files[path];
            Occurrences(roles, RoleDefinition(DataSender)).ShouldBe(published.Count, $"{module} should send to its {published.Count} events' topics alone:\n{roles}");
            Occurrences(roles, RoleDefinition(DataReceiver)).ShouldBe(consumed.Count, $"{module} should receive from its {consumed.Count} subscriptions alone:\n{roles}");
            foreach (var @event in published)
            {
                roles.ShouldContain($"'{Topic(@event)}'", Case.Sensitive, $"{module} may not send to its event {@event}'s topic:\n{roles}");
            }

            foreach (var @event in consumed)
            {
                roles.ShouldContain($"'{Topic(@event)}'", Case.Sensitive, $"{module}'s subscription to {@event} is not in its roles:\n{roles}");
            }
        }
    }

    /// <summary>A role assignment's role, as the Bicep names it.</summary>
    private static string RoleDefinition(string roleId) => $"roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', '{roleId}')";

    /// <summary>The topic of an event, as Wolverine names it: the event's full name in lower case (docs/adr/0053).</summary>
    private static string Topic(string @event) => @event.ToLowerInvariant();

    private static int Occurrences(string text, string value)
    {
        var count = 0;
        for (var index = text.IndexOf(value, StringComparison.OrdinalIgnoreCase); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }

        return count;
    }

    private static async Task<IDistributedApplicationTestingBuilder> ModelAsync(string environment) =>
        environment == RunMode
            ? await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(TestContext.Current.CancellationToken)
            : await PublishedAppHost.ModelAsync(environment, TestContext.Current.CancellationToken);

    /// <summary>A setting given as a plain string, or as a parameter with a default.</summary>
    private static string? Text(object value) => value switch
    {
        string text => text,
        ParameterResource parameter => parameter.Default?.GetDefaultValue(),
        _ => throw new ShouldAssertException($"Expected a plain setting, found {value.GetType().Name}."),
    };

    /// <summary>The resource's environment as the model sets it, values unresolved.</summary>
    private static async Task<Dictionary<string, object>> EnvironmentAsync(IDistributedApplicationTestingBuilder builder, Aspire.Hosting.Dotnet.DotnetProjectResource resource)
    {
        var context = new EnvironmentCallbackContext(builder.ExecutionContext, resource, cancellationToken: TestContext.Current.CancellationToken);
        foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        return context.EnvironmentVariables.ToDictionary(variable => variable.Key, variable => variable.Value, StringComparer.Ordinal);
    }
}

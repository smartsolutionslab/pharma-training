using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

[assembly: AssemblyFixture(typeof(SmartSolutionsLab.PharmaTraining.Integration.Tests.AspireFixture))]

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>The whole application, started once per test run on empty containers.</summary>
public sealed partial class AspireFixture : IAsyncLifetime
{
    /// <summary>Every editorial model limit of this run, per minute and per day, for content review and test draft alike.</summary>
    public const int EditorialModelLimit = 50;

    /// <summary>The content search's limit of this run (#616 D8), per minute and per day, far above what its searches use.</summary>
    public const int EditorialContentSearchLimit = 10_000;

    /// <summary>The per-address limit on public certificate verification of this run, per minute (docs/adr/0029).</summary>
    public const int CertificationVerificationLimit = 20;

    /// <summary>The per-address limit on public certificate verification of this run, per day.</summary>
    public const int CertificationVerificationDailyLimit = 1000;

    /// <summary>How often Certification purges erased persons' certificates in this run (#115, slice 5), down from a day.</summary>
    public static readonly TimeSpan ErasedCertificatePurgeInterval = TimeSpan.FromSeconds(1);

    /// <summary>How many invitations one user may accept a minute in this run (docs/adr/0004), raised from the default 10.</summary>
    public const int OrganisationAcceptsPerMinute = 30;

    /// <summary>
    /// The run's per-user limit on agent runs, a minute and a day alike (docs/adr/0059): AgentUiTests reaches it as
    /// visitor, whom no other test runs an agent as; every other caller stays far below it.
    /// </summary>
    public const int AgentRunLimit = 10;

    /// <summary>How many invitation mails one user may send a UTC day in this run (#265), raised from the default 100.</summary>
    public const int InvitationMailsPerSenderPerDay = 1000;

    /// <summary>How often Learning's and Assessment's announcement sweeps run in this run (#277), lowered from the default minute.</summary>
    public static readonly TimeSpan AnnouncementSweepInterval = TimeSpan.FromSeconds(1);

    /// <summary>How long the sweeps leave a stored event to its handler in this run (#277), lowered from the default two minutes.</summary>
    public static readonly TimeSpan AnnouncementGracePeriod = TimeSpan.FromSeconds(5);

    /// <summary>How often Compliance's, Learning's and Certification's sweeps of erased persons' messages run in this run (#439), lowered from the default minute.</summary>
    public static readonly TimeSpan ErasedPersonMessageSweepInterval = TimeSpan.FromSeconds(1);

    // Twice the largest start-up of the green CI runs listed in #134 (204 s), rounded up to the minute. Before #126 the
    // edge and every service host were rebuilt at each start, which took 3.5 to over 5 minutes; now every project starts
    // from the AppHost's build. The fixture logs each run's start-up beside this limit.
    private static readonly TimeSpan StartupTimeout = TimeSpan.FromMinutes(7);

    private DistributedApplication? app;

    private ILogger? logger;

    private TimeSpan startedIn;

    private readonly FakeEmbeddingsServer embeddings = new();

    /// <summary>
    /// The host's model, embeddings and chat on one endpoint: a stand-in on this machine, which a test can hold an
    /// embeddings answer back from and give a chat answer.
    /// </summary>
    public FakeEmbeddingsServer Embeddings => embeddings;

    public DistributedApplication App => app ?? throw new InvalidOperationException("The application has not started.");

    /// <summary>
    /// Where a service host that crashes natively writes its mini dump (#580): one directory per machine, which CI uploads
    /// when a shard fails. A host ended by SIGKILL writes none.
    /// </summary>
    public static readonly string DumpDirectory = Path.Combine(Path.GetTempPath(), "pharma-training-dumps");

    /// <summary>The service hosts the fixture waits for and watches: every project resource no other waits to finish.</summary>
    public IReadOnlyList<string> Services { get; private set; } = [];

    /// <summary>The edge's resource, which every client of the tests calls.</summary>
    private const string EdgeResource = "host";

    /// <summary>The Service Bus emulator's resource, whose log an asked-for trace keeps (#596).</summary>
    private const string MessagingResource = "messaging";

    /// <summary>
    /// The receive log's category (<c>ReceivedEnvelopeLog</c> in <c>src/Host</c>), which the fixture alone raises to
    /// <c>Debug</c> on every service host, so each envelope a host takes from Service Bus is in the run's log (#590).
    /// </summary>
    private const string ReceiveLogCategory = "SmartSolutionsLab.PharmaTraining.Host.Messaging.ReceivedEnvelopeLog";

    /// <summary>Each time a service stopped during the run, as the fixture saw it.</summary>
    public IReadOnlyCollection<ServiceStop> ServiceStops => [.. serviceStops];

    private readonly ConcurrentQueue<ServiceStop> serviceStops = new();

    private readonly ConcurrentDictionary<string, string> serviceStates = new(StringComparer.Ordinal);

    private readonly CancellationTokenSource stopWatching = new();

    private Task watching = Task.CompletedTask;

    private ServiceLogs? serviceLogs;

    private ResourceLogFile? messagingLog;

    /// <summary>What every service host has logged this run: its last line and each envelope it received from Service Bus (#590).</summary>
    public ServiceLogs ServiceLogs => serviceLogs ?? throw new InvalidOperationException("The application has not been built.");

    // The edge's address once the app has started; until then the guard has nothing to compare (#580).
    private Uri? edge;

    public async ValueTask InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(StartupTimeout);
        var started = TimeProvider.System.GetTimestamp();
        // The demo seeder (#457) is off for the run: no test sees demo data or waits for it. DemoSeederTests runs it as a
        // process of its own against this run's endpoints.
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(
            ["--DemoSeeder:Enabled=false"],
            timeout.Token);

        // Tests start from empty containers: never a developer's data, never a password a volume remembers. The containers
        // end with the run, never a developer's persistent ones, which run mode keeps between runs (ContainerLifetimes).
        foreach (var resource in builder.Resources)
        {
            foreach (var volume in resource.Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Type == ContainerMountType.Volume).ToList())
            {
                resource.Annotations.Remove(volume);
            }

            foreach (var lifetime in resource.Annotations.OfType<ContainerLifetimeAnnotation>().ToList())
            {
                resource.Annotations.Remove(lifetime);
            }

            // A developer's persistent Keycloak and Mailpit keep their fixed host ports (8080, 8025) after the AppHost
            // stops, so the run's containers take ports of their own; the tests read every address from the app.
            if (resource.Annotations.OfType<ContainerImageAnnotation>().Any())
            {
                foreach (var endpoint in resource.Annotations.OfType<EndpointAnnotation>())
                {
                    endpoint.Port = null;
                }
            }
        }

        // The integration tests run the application as a developer without a key does, with no model configured: the run
        // shows the application starting that way, and never uses a developer's own endpoint or key from user secrets.
        builder.Configuration["Parameters:azure-openai-endpoint"] = string.Empty;
        builder.Configuration["Parameters:azure-openai-api-key"] = string.Empty;

        // The run sets every editorial model limit (docs/adr/0020) to EditorialModelLimit, a minute and a day alike, so
        // EditorialModelLimitsTests reaches it with editor-b, a user only they call the model as. Every other test shares
        // the editor's budget, which this leaves far above what they use (a handful of calls per endpoint in the whole run),
        // and above the default 10 a minute, so no test is refused for another's calls.
        var editorial = builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == "editorial"));
        foreach (var setting in new[] { "ContentReview__PerMinute", "ContentReview__PerDay", "TestDraft__PerMinute", "TestDraft__PerDay" })
        {
            editorial.WithEnvironment(
                $"Editorial__ModelLimits__{setting}",
                EditorialModelLimit.ToString(CultureInfo.InvariantCulture));
        }

        // The run uses four eyes (docs/adr/0007, #246), so its refusals and another editor's publish are shown end to end
        // without a second application run: every test publishes as editor-c (EditorialWorkflow.Publisher), who neither
        // submits nor approves. The default, four eyes off, is the unit tests' of the domain, the handler and EditorialSettings.
        editorial.WithEnvironment("Editorial__FourEyes", "true");

        // Editorial indexes and searches its published course content (#616 D9), so its embeddings use the fixture's
        // stand-in, as the assistant's do, with a key-shaped value Azure does not accept. Its chat deployment stays empty,
        // so its chat client still fails with ModelNotConfiguredException and its content review and test draft keep
        // answering 503 model-not-configured. The content search's limit is far above what the run's searches use, so
        // EditorialCourseContentSearchTests polls the search until the index has caught up without being refused.
        editorial.WithEnvironment("AzureOpenAI__Endpoint", embeddings.Endpoint)
            .WithEnvironment("AzureOpenAI__ApiKey", "not-a-real-key")
            .WithEnvironment("AzureOpenAI__Deployment", string.Empty);
        foreach (var setting in new[] { "ContentSearch__PerMinute", "ContentSearch__PerDay" })
        {
            editorial.WithEnvironment(
                $"Editorial__ModelLimits__{setting}",
                EditorialContentSearchLimit.ToString(CultureInfo.InvariantCulture));
        }

        // The run sets the per-address verification limit (docs/adr/0029) to CertificationVerificationLimit a minute, so
        // CertificationVerificationTests reaches it in a few dozen calls, and the day far above it, so the minute alone
        // refuses. Every local caller reaches Certification from one address, the edge's, so every call of the run shares
        // one count: only that collection calls /certification/verify, and it leaves the minute's window reset.
        var certification = builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == "certification"));
        certification.WithEnvironment(
            "Certification__VerificationLimits__PerMinute",
            CertificationVerificationLimit.ToString(CultureInfo.InvariantCulture));
        certification.WithEnvironment(
            "Certification__VerificationLimits__PerDay",
            CertificationVerificationDailyLimit.ToString(CultureInfo.InvariantCulture));

        // Certification purges an erased person's retained certificates once no pharmacy keeps them (#115, slice 5), once a
        // day by default; the run purges every ErasedCertificatePurgeInterval, so PersonErasureTests sees a shortened
        // period take effect within seconds.
        certification.WithEnvironment(
            "Certification__ErasedCertificatePurge__Interval",
            ErasedCertificatePurgeInterval.ToString("c", CultureInfo.InvariantCulture));

        // The accept tests accept as employee-a up to about 15 times in quick succession, more than the default 10 a minute
        // (docs/adr/0004), so the run raises the per-minute accept limit to OrganisationAcceptsPerMinute; every user stays
        // under it, and only OrganisationAcceptLimitTests accepts as visitor, to reach it.
        var organisation = builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == "organisation"));
        organisation.WithEnvironment(
            "Organisation__AcceptLimit__PerMinute",
            OrganisationAcceptsPerMinute.ToString(CultureInfo.InvariantCulture));

        // Every invite and renewal as owner counts on owner's one sender tally (#265), about 50 a run and growing, more
        // than the default 100 a day would leave room for. The run raises the cap to InvitationMailsPerSenderPerDay, and
        // OrganisationMailRecipientAndSenderLimitsTests reaches it with editor-b, a user only it invites as.
        organisation.WithEnvironment(
            "Organisation__InvitationLimits__MailsPerSenderPerDay",
            InvitationMailsPerSenderPerDay.ToString(CultureInfo.InvariantCulture));

        // The announcement sweeps (#277) announce a stored ContentCompleted or ExaminationPassed whose announcement never
        // left once it is older than the grace period, every interval. The defaults (a minute, two minutes) would keep
        // LearningAnnouncementSweepTests and AssessmentAnnouncementSweepTests waiting for minutes, so the run sweeps every
        // AnnouncementSweepInterval after AnnouncementGracePeriod. Five seconds is still far above the milliseconds a
        // report or submit takes between its append and its outbox commit, even under CI load, so no other test's
        // announcement is ever taken for a lost one.
        foreach (var (service, module) in new[] { ("learning", "Learning"), ("assessment", "Assessment") })
        {
            var sweeping = builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == service));
            sweeping.WithEnvironment(
                $"{module}__AnnouncementSweep__Interval",
                AnnouncementSweepInterval.ToString("c", CultureInfo.InvariantCulture));
            sweeping.WithEnvironment(
                $"{module}__AnnouncementSweep__GracePeriod",
                AnnouncementGracePeriod.ToString("c", CultureInfo.InvariantCulture));
        }

        // The sweeps of erased persons' messages (#439) remove the dead letters and handled envelopes of a tombstoned
        // person's membership messages every interval. The default minute would keep ErasedPersonMessageSweepTests
        // waiting, so the run sweeps every ErasedPersonMessageSweepInterval. A sweep only ever removes rows of tombstoned
        // persons, and every test that plants a tombstone uses a fresh person, so no other test's row is ever swept.
        foreach (var (service, module) in new[] { ("compliance", "Compliance"), ("learning", "Learning"), ("certification", "Certification") })
        {
            builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == service))
                .WithEnvironment(
                    $"{module}__ErasedPersonMessageSweep__Interval",
                    ErasedPersonMessageSweepInterval.ToString("c", CultureInfo.InvariantCulture));
        }

        // The assistant indexes and searches the project's records and runs agents, so it gets a model: the fixture's
        // embeddings stand-in, which ends in /v1 and is used as is, with a key-shaped value Azure does not accept. It
        // answers embeddings, and a chat request with the FakeChatClient a test gave it, else a 404. Besides it, only
        // Editorial's index embeds (above); every other service keeps the run's missing model, so their model endpoints
        // still answer 503 model-not-configured (docs/adr/0059).
        builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == "assistant"))
            .WithEnvironment("AzureOpenAI__Endpoint", embeddings.Endpoint)
            .WithEnvironment("AzureOpenAI__ApiKey", "not-a-real-key")
            // Its agents answer through the host's stand-in model (Development only), as the AppHost's model-stand-in would
            // have every host's: the other services keep the run's missing model.
            .WithEnvironment("Agents__ModelStandIn", "true")
            // AgentUiTests reaches the per-user run limit as visitor in AgentRunLimit runs, and its body-limit tests run as
            // editor-c, whom no other test runs an agent as; every other user's few runs stay below the limit.
            .WithEnvironment("Agents__Limits__PerMinute", AgentRunLimit.ToString(CultureInfo.InvariantCulture))
            .WithEnvironment("Agents__Limits__PerDay", AgentRunLimit.ToString(CultureInfo.InvariantCulture));

        // A service host is every project resource no other resource waits to complete; the migration runners finish by
        // design and are waited on that way (#543).
        var completing = builder.Resources
            .SelectMany(resource => resource.Annotations.OfType<WaitAnnotation>())
            .Where(wait => wait.WaitType == WaitType.WaitForCompletion)
            .Select(wait => wait.Resource.Name)
            .ToHashSet(StringComparer.Ordinal);
        Services = [.. builder.Resources.OfType<DotnetProjectResource>().Select(resource => resource.Name).Where(name => !completing.Contains(name)).Order(StringComparer.Ordinal)];

        // A host that crashes natively logs nothing; the runtime then writes a small dump of it, named after the
        // executable, its pid and the time, which CI keeps when a shard fails (#580).
        Directory.CreateDirectory(DumpDirectory);
        foreach (var service in Services)
        {
            builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == service))
                .WithEnvironment("DOTNET_DbgEnableMiniDump", "1")
                .WithEnvironment("DOTNET_DbgMiniDumpType", "1")
                .WithEnvironment("DOTNET_DbgMiniDumpName", Path.Combine(DumpDirectory, "%e.%p.%t.dmp"))
                // Every envelope the host takes from Service Bus, logged before its inbox stores it, so an inbox wait that
                // times out can say whether the envelope was ever received (#590). This run only; no committed setting does.
                .WithEnvironment($"Logging__LogLevel__{ReceiveLogCategory}", "Debug");
        }

        // Asked for by PHARMA_SERVICE_BUS_TRACE alone: an EventPipe trace of each service host's Service Bus receive links
        // and the emulator's log, to tell a link detached with transfers in flight from a delivery the emulator counted but
        // never sent (#596). Without the variable nothing is traced.
        var trace = ServiceBusTrace.Directory(Environment.GetEnvironmentVariable(ServiceBusTrace.Variable));
        if (trace is not null)
        {
            Directory.CreateDirectory(trace);
            foreach (var service in Services)
            {
                var traced = builder.CreateResourceBuilder(builder.Resources.OfType<DotnetProjectResource>().Single(resource => resource.Name == service));
                foreach (var (name, value) in ServiceBusTrace.EnvironmentFor(service, trace))
                {
                    traced.WithEnvironment(name, value);
                }
            }
        }

        // Every client the tests take from the app refuses at once a request to a service whose host has stopped (#580).
        builder.Services.ConfigureHttpClientDefaults(http => http.AddHttpMessageHandler(() => new StoppedServiceGuard(StopOf)));

        app = await builder.BuildAsync(timeout.Token);
        logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger<AspireFixture>();

        // Watched from before the start to the end of the run, so a service that ends, at start-up or later, is named in
        // the run's log with its state and exit code; a host that ends without a word leaves nothing else to go on (#543).
        watching = WatchServicesAsync(app, stopWatching.Token);
        serviceLogs = ServiceLogs.Watch(app, Services, stopWatching.Token);
        if (trace is not null)
        {
            messagingLog = ResourceLogFile.Write(
                app,
                MessagingResource,
                ServiceBusTrace.MessagingLog(trace),
                stopWatching.Token);
        }

        await app.StartAsync(timeout.Token);
        await WaitUntilEveryServiceIsHealthyAsync(app, timeout.Token);
        edge = app.GetEndpoint(EdgeResource, "http");

        // In the run's log, so a slow start shows how close it came to the limit before it ever reaches it.
        startedIn = TimeProvider.System.GetElapsedTime(started);
        LogStarted(logger, startedIn, StartupTimeout);
    }

    /// <summary>
    /// Waits until every service host is healthy, so no test meets a service still starting; one that never gets there
    /// fails the start, named with its last state, instead of leaving tests to time out against it one by one (#543).
    /// </summary>
    private async Task WaitUntilEveryServiceIsHealthyAsync(
        DistributedApplication application,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.WhenAll(Services.Select(service => application.ResourceNotifications.WaitForResourceHealthyAsync(
                service,
                cancellationToken)));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            var states = Services.Select(service => $"{service}: {serviceStates.GetValueOrDefault(service, "no state seen")}");
            throw new TimeoutException($"Not every service host became healthy within {StartupTimeout}. Last states: {string.Join(", ", states)}.");
        }
    }

    /// <summary>Records and logs each time a service host stops: enters Exited, Finished or FailedToStart from another state.</summary>
    private async Task WatchServicesAsync(
        DistributedApplication application,
        CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var change in application.ResourceNotifications.WatchAsync(cancellationToken))
            {
                var service = change.Resource.Name;
                var state = change.Snapshot.State?.Text;
                if (state is null || !Services.Contains(service, StringComparer.Ordinal)) continue;

                var previous = serviceStates.GetValueOrDefault(service);
                serviceStates[service] = state;
                if (KnownResourceStates.TerminalStates.Contains(state) && previous != state)
                {
                    var stop = new ServiceStop(
                        service,
                        state,
                        change.Snapshot.ExitCode,
                        TimeProvider.System.GetUtcNow(),
                        MemorySnapshot.Take());
                    serviceStops.Enqueue(stop);
                    LogServiceStopped(logger!, stop.Service, stop.State, stop.ExitCode, stop.At, stop.Memory);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The run is over.
        }
    }

    public HttpClient CreateHostClient() => App.CreateHttpClient(EdgeResource);

    /// <summary>
    /// The stop that refuses the request (#580, #584): the edge's while it is stopped, else that of the service the request
    /// names behind the edge, with or without its <c>/api</c> prefix, while that host is stopped (<see cref="StoppedServiceLookup"/>).
    /// </summary>
    private ServiceStop? StopOf(Uri request) => StoppedServiceLookup.StopFor(
        request,
        edge,
        EdgeResource,
        Services,
        serviceStates,
        serviceStops);

    /// <summary>A client calling the host as a realm user; local users' passwords equal their names.</summary>
    public async Task<HttpClient> CreateHostClientAsync(string user)
    {
        var accessToken = await RequestAccessTokenAsync(user);

        var client = CreateHostClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    /// <summary>The access token the realm issues to a local user, whose password equals their name.</summary>
    public async Task<string> RequestAccessTokenAsync(string user)
    {
        using var identity = new HttpClient { BaseAddress = App.GetEndpoint("keycloak", "http") };
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "password",
            ["client_id"] = "pharma-training-web",
            ["username"] = user,
            ["password"] = user,
        });
        using var response = await identity.PostAsync(
            new Uri("/realms/pharma-training/protocol/openid-connect/token", UriKind.Relative),
            form);
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenResponse>()
            ?? throw new InvalidOperationException("The realm returned no token.");
        return token.AccessToken;
    }

    public async ValueTask DisposeAsync()
    {
        if (app is not null)
        {
            // Again at the end, where a CI log's tail (all a job-log viewer may show) still has it.
            if (logger is not null)
            {
                LogStarted(logger, startedIn, StartupTimeout);
                foreach (var stop in serviceStops)
                {
                    LogServiceStopped(logger, stop.Service, stop.State, stop.ExitCode, stop.At, stop.Memory);
                }
            }

            await stopWatching.CancelAsync();
            await watching;
            if (serviceLogs is not null)
            {
                await serviceLogs.DisposeAsync();
            }

            if (messagingLog is not null)
            {
                await messagingLog.DisposeAsync();
            }

            await app.DisposeAsync();
        }

        stopWatching.Dispose();
        await embeddings.DisposeAsync();
    }

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Service host {Service} stopped: {State}, exit code {ExitCode}, at {At:O}. Memory then: {Memory}. A test may stop one on purpose (ComplianceRestart); any other stop fails its service's requests through the edge at once (#543, #580).")]
    private static partial void LogServiceStopped(
        ILogger logger,
        string service,
        string state,
        int? exitCode,
        DateTimeOffset at,
        MemorySnapshot? memory);

    [LoggerMessage(Level = LogLevel.Information, Message = "The application started in {Elapsed} (limit {StartupTimeout})")]
    private static partial void LogStarted(
        ILogger logger,
        TimeSpan elapsed,
        TimeSpan startupTimeout);

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string AccessToken);
}

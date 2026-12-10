var builder = DistributedApplication.CreateBuilder(args);

// Published (aspire publish -e staging|production), everything runs in one Azure Container Apps environment and every
// secret is a parameter the deployment sets, kept in a Key Vault; run mode has neither (docs/adr/0005).
builder.AddContainerAppsEnvironment();
var secrets = DeploymentSecrets.For(builder);
// Published, each app reads the Key Vault secrets it references alone, computed once the model is final, whatever is added
// after this line (docs/adr/0005).
await secrets.GrantEachAppTheSecretsItReadsAsync(builder);

// The server alone: every service gets a database of its own on it, in the AppHost's loop over the services.
var postgres = builder.AddDatabaseServer(secrets);
// The one SMTP server Keycloak and the services send through: Mailpit in run mode, whose inbox is http://localhost:8025;
// published, the server the deployment names in the smtp-* parameters (Wiring/MailServer.cs, docs/adr/0004 and 0005).
var mail = MailServer.Add(builder, secrets);
// Published, the MigrationRunner's image, which every service and Keycloak run as their init container; nothing in run mode.
var migrations = builder.AddMigrations();
// Keycloak runs as a plain container. In run mode its administrator is "admin", with a password Aspire generates once and
// keeps in the AppHost's user secrets, the realm in ./realms is imported on first start in start-dev, and its data stays on
// a volume. Published, the deployment sets the administrator and the mail server (Wiring/KeycloakSettings.cs); it runs an
// image built with the published realm (./keycloak), imported once, and keeps its data in its own database as its own
// role, keycloak_app, which its init container ensures (Wiring/KeycloakPublishing.cs); it never runs a second replica. In
// both modes it carries the realm's login theme in the app's look, ./keycloak/themes/pharma-training (docs/adr/0050).
var keycloak = builder.AddContainer("keycloak", KeycloakPublishing.Image, KeycloakPublishing.Tag)
    .WithAdministrator(secrets)
    .WithMailServer(mail, secrets)
    .WithEnvironment("KC_HEALTH_ENABLED", "true")
    .WithHttpEndpoint(port: 8080, targetPort: 8080)
    .WithHttpEndpoint(targetPort: 9000, name: "management")
    .WithHttpHealthCheck("/health/ready", endpointName: "management")
    .WithSingleReplica()
    .WithRealmAndStore(postgres, migrations, secrets);
// The confidential client pharma-training-erasure, whose secret Keycloak's realm import reads and the services that delete
// an erased person's account alone (Wiring/AccountDeletion.cs, docs/adr/0041).
var erasureClientSecret = keycloak.WithErasureClient(secrets);
// Published, the browser reaches Keycloak through the auth proxy alone, at https://auth.<the environment's default domain>,
// which forwards the realm pharma-training and the static resources (Wiring/AuthProxy.cs); in run mode, Keycloak's own
// endpoint. That address is the issuer the edge and every service validate.
var auth = builder.AddAuthProxy(keycloak);
var authority = AuthProxy.Authority(keycloak, auth);
// Blob storage: one account, a container per module in the services' loop (docs/adr/0002). Each service signs short-lived
// upload and read URLs for its own container only: with Azurite's account key in run mode; published, with a user
// delegation key under its own identity, which may use its own container alone (Wiring/BlobContainerAccess.cs).
var storage = builder.AddBlobStorage();
// Published, the environment runs in a virtual network, and the server and the Key Vault are reached through private
// endpoints in it alone, with no public endpoint of their own; the services reach the blobs through one too, while the
// account's public endpoint stays for the browsers' signed URLs (Wiring/PrivateNetwork.cs, docs/adr/0038).
builder.AddPrivateNetwork(secrets, postgres, storage);
// Messaging on Azure Service Bus: the emulator in run mode, a namespace without keys once published, with a topic per
// integration event and a subscription per consuming module; published, each service may send to its own events' topics
// and receive from its own subscriptions alone (Wiring/Messaging.cs, docs/adr/0053).
var messaging = builder.AddMessaging();
// Models deployed in your own Azure OpenAI resource in an EU region, through its OpenAI v1 endpoint; nothing is
// provisioned (docs/adr/0001). Set the endpoint (https://<resource>.openai.azure.com) and the key with dotnet user-secrets
// (Parameters:azure-openai-endpoint, Parameters:azure-openai-api-key) or the deployment's secret store. Both are optional:
// unset, nothing waits for them and the services are not given them, so the application starts without a model, and a
// request that needs it answers 503 model-not-configured. Neither value is published to a manifest as a default. The deployment must name one in that resource (gpt-5 for harder questions).
var azureOpenAIEndpoint = builder.AddParameter("azure-openai-endpoint").AsOptional();
var azureOpenAIDeployment = builder.AddParameter("azure-openai-deployment", "gpt-5-mini", publishValueAsDefault: true);
// Published, the key is a secret the deployment must set, kept in the Key Vault (docs/adr/0006).
var azureOpenAIApiKey = secrets.IsPublishing
    ? secrets.Secret("azure-openai-api-key")
    : builder.AddParameter("azure-openai-api-key", secret: true).AsOptional();
// The embedding deployment must name one in the same resource: text-embedding-3-small (1536 dimensions) by default. A model
// of another size needs vector tables of that size. Course text goes to it as chat text goes to the chat deployment, so
// ADR 0001's and 0006's limits apply to it too (docs/adr/0059).
var azureOpenAIEmbeddingDeployment = builder.AddParameter(
    "azure-openai-embedding-deployment",
    "text-embedding-3-small",
    publishValueAsDefault: true);
// The agents' stand-in model, for tests: only the integration tests and e2e.sh set it to true, and a host takes it in
// Development only, answering every agent without the provider's model. Published, it is always false.
var modelStandIn = builder.ExecutionContext.IsRunMode
    ? ReferenceExpression.Create($"{builder.AddParameter("model-stand-in", () => builder.Configuration["Parameters:model-stand-in"] ?? "false")}")
    : ReferenceExpression.Create($"false");
// The edge's own client in the realm, pharma-training-edge, for what the edge asks the services itself: their agents, at
// startup (Wiring/EdgeClient.cs).
var edgeClientSecret = keycloak.WithEdgeClient(secrets);

var host = builder.AddDotnetProject("host", "../Edge/Edge.csproj")
    // With the auth proxy, the one entry from outside once published; the services, Keycloak and the broker stay inside.
    .WithExternalHttpEndpoints()
    .WithHttpHealthCheck("/health")
    .WithReference(keycloak.GetEndpoint("http"))
    .WaitFor(keycloak)
    .WithEnvironment("Authentication__Authority", authority)
    // The edge asks every service for its agents at startup as its own client (Wiring/EdgeClient.cs).
    .AsEdgeClient(keycloak, edgeClientSecret, secrets)
    // The deployment its /api/config.json reports, which the demo seeder checks before it sends a credential to staging:
    // published, the environment's name (aspire publish -e staging|production); in run mode, never one of those
    // (Wiring/DemoSeeding.cs, docs/adr/0042).
    .WithDeploymentName()
    // Published, the client's address is the one the ingress appended to X-Forwarded-For (Wiring/IngressForwarding.cs).
    .TrustsTheIngressHop()
    // Published, the edge's image carries the web app's build and serves it; the browser reads its identity provider from
    // the edge's /config.json (Wiring/WebBuild.cs, docs/adr/0005).
    .PublishWithTheWebBuild();
// Published, the realm's web client accepts the edge's origin, which serves the web app.
keycloak.WithWebOrigin(host);

// Links in mail lead into the web app, for the services that send mail: its dev server when run, its public address (the parameter frontend-url) deployed,
// which no endpoint reference knows.
ReferenceExpression frontendUrl;
IResourceBuilder<ParameterResource>? frontendUrlParameter = null;
if (builder.ExecutionContext.IsRunMode)
{
    // The web app's dev server, run mode only: published, the edge serves its build (docs/adr/0005). It reads its identity
    // provider from the edge's /config.json, through the dev server's proxy.
    var web = builder.AddViteApp("web", "../../web/app")
        .WithPnpm()
        // OIDC redirect URIs name this port; the dev server proxies /api to the host.
        .WithEndpoint("http", endpoint => endpoint.Port = 5173)
        .WithReference(host)
        .WaitFor(host)
        .WaitFor(keycloak);
    // The browser PUTs uploads and GETs files with the signed URLs, straight to blob storage, from the web app's origin alone.
    storage.AllowBrowserAccessFrom(web);
    frontendUrl = ReferenceExpression.Create($"{web.GetEndpoint("http")}");
    // Demo data, seeded through the edge once it, Keycloak and the web app are up; off with DemoSeeder:Enabled=false
    // (Wiring/DemoSeeding.cs, docs/adr/0042).
    builder.AddDemoSeeder(host, web, keycloak);
}
else
{
    // The storage account's CORS rule allows it and mail links lead to it: an https origin, which publishing checks.
    frontendUrlParameter = builder.AddParameter("frontend-url").RequireHttpsOrigin();
    frontendUrl = ReferenceExpression.Create($"{frontendUrlParameter}");
}

foreach (var (module, project) in builder.ServiceHosts())
{
    // The service's own database on the one server, named after its module.
    var database = postgres.AddModuleDatabase(module);
    // The service's own blob container on the one storage account, named after its module; it reads it as the
    // connection string blobs and signs URLs for it alone.
    var blobs = storage.AddBlobContainer($"{module}-blobs", module);
    // Every service's launch profile names the same port; under the AppHost each gets one of its own.
    var service = builder.AddServiceHost(module, project)
        .WithEndpoint("http", endpoint => endpoint.Port = null)
        .WithHttpHealthCheck("/health")
        // Published, its internal ingress's X-Forwarded-For hop is taken off, leaving the client's the edge sent.
        .TrustsTheIngressHop()
        .WithConnectionStringsOnly(secrets)
        // The module's migrations, in its database alone, before the service starts: a project of its own in run mode,
        // the service's init container once published (Wiring/Migrations.cs).
        .RunsMigrationsFirst(module, database, migrations, secrets)
        // Its own database, as its module's role once published (Wiring/Databases.cs).
        .WithModuleDatabase(database, secrets)
        .WaitFor(database)
        // No wait for Keycloak: the service reads its metadata on the first request that carries a token, so it starts
        // beside Keycloak instead of after it. The edge waits for Keycloak, so the application is healthy once a user can
        // sign in.
        .WithReference(keycloak.GetEndpoint("http"))
        .WithEnvironment("Authentication__Authority", authority)
        .WithMessaging(messaging, module)
        .WithBlobContainer(blobs, "blobs")
        .WithEnvironment("AzureOpenAI__Endpoint", azureOpenAIEndpoint)
        .WithEnvironment("AzureOpenAI__Deployment", azureOpenAIDeployment)
        .WithEnvironment("AzureOpenAI__EmbeddingDeployment", azureOpenAIEmbeddingDeployment)
        .WithEnvironment("Agents__ModelStandIn", modelStandIn)
        .WithSecret("AzureOpenAI__ApiKey", azureOpenAIApiKey, secrets);

    // Only a service whose project says <SendsMail>true</SendsMail> gets the mail server and the web app's address its
    // links lead to; published, the others never reference the mail secret, so they are not granted it (docs/adr/0004).
    if (ServiceHostProjects.SendsMail(project))
    {
        service.WithMail(mail, secrets)
            .WithEnvironment("Frontend__BaseUrl", frontendUrl);
    }
    else if (ServiceHostProjects.LinksToFrontend(project))
    {
        // A service that links into the web app without mailing, as its project says with <LinksToFrontend>true</LinksToFrontend>,
        // gets the web app's address alone: such a host prints links into the web app on documents it renders.
        service.WithEnvironment("Frontend__BaseUrl", frontendUrl);
    }

    // Only a service whose project says <ManagesAccounts>true</ManagesAccounts> gets Keycloak's admin API and the erasure
    // client's secret, which administers every account; published, the others are not granted it (docs/adr/0041).
    if (ServiceHostProjects.ManagesAccounts(project))
    {
        service.ManagesAccounts(keycloak, erasureClientSecret, secrets);
    }

    // A service whose project says <ActsThroughTheEdge>true</ActsThroughTheEdge> calls other modules through the edge, as
    // the caller, so it is given the edge's address, internal once published; it does not wait for the edge, which waits
    // for every service (Wiring/EdgeCallers.cs).
    if (ServiceHostProjects.ActsThroughTheEdge(project))
    {
        service.ReachesTheEdge(host);
    }

    // The edge routes /<module>/... to the service it finds under the module's name, listed under Edge:Modules.
    host.WithReference(service)
        .WithEnvironment($"Edge__Modules__{module}", module)
        .WaitFor(service);
}

// Published, the browser uses the signed URLs from the edge's origin, which serves the web app, and from the web app's
// public address, frontend-url, alone (docs/adr/0002); index.html's Content-Security-Policy lets the page call blob
// storage's origin, Edge:BlobEndpoint, and none other but the edge's and the identity provider's (docs/adr/0005).
if (frontendUrlParameter is not null)
{
    storage.AllowBrowserAccessFromEdge(host, frontendUrlParameter);
    host.WithEnvironment("Edge__BlobEndpoint", storage.Resource.BlobEndpoint);
}

// In run mode every container outlives the AppHost, so a restart finds them running and healthy (Wiring/ContainerLifetimes.cs).
builder.KeepContainersBetweenRuns();

builder.Build().Run();

// verify #783: an AppHost change publishes in one job; this pull request is never merged.

using System.Text.RegularExpressions;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Azure;
using Aspire.Hosting.Testing;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// E4 (#114 PR-D): published, the edge serves the web app. The web app is built once, as an image of its own from the pnpm
/// workspace (<c>web/Dockerfile</c>, context <c>web/</c>, so the lockfile is in it), which is never run: its build output is
/// copied into the edge's image under <c>./wwwroot</c>, and it is no Container App. Run mode keeps the dev server on 5173,
/// which OIDC redirect URIs name; the web app reads its identity provider from the edge at runtime (<c>/config.json</c>), so
/// nothing hands it one at build time.
/// </summary>
[Trait("Module", "All")]
public partial class AppHostEdgeTests
{
    private const string Web = "web";

    /// <summary>The service whose tools call other modules through the edge (#616, D10).</summary>
    private const string Assistant = "assistant";

    /// <summary>The edge's address by service discovery, as a service referencing the edge's <c>http</c> endpoint is given it.</summary>
    private const string EdgeAddress = "services__host__http__0";

    /// <summary>The edge's <c>https</c> address by service discovery, as Aspire writes it for a reference to the edge.</summary>
    private const string EdgeSecureAddress = "services__host__https__0";

    /// <summary>The Container Apps environment's default domain, as the published Bicep names it.</summary>
    private const string DefaultDomain = "${aca_outputs_azure_container_apps_environment_default_domain}";

    private static readonly TimeSpan ModelTimeout = TimeSpan.FromMinutes(1);

    /// <summary>The repository's root, two folders above the AppHost's project folder (src/AppHost).</summary>
    private static readonly string RepositoryRoot = Path.GetFullPath(Path.Combine(
        Projects.AppHost.ProjectPath.EndsWith(
            ".csproj",
            StringComparison.Ordinal) ? Path.GetDirectoryName(Projects.AppHost.ProjectPath)! : Projects.AppHost.ProjectPath,
        "..",
        ".."));

    private static Dictionary<string, object?> WebBuildArguments(IDistributedApplicationTestingBuilder builder)
    {
        var web = builder.Resources.SingleOrDefault(resource => resource.Name == Web);
        web.ShouldNotBeNull($"Published, there is no resource '{Web}'.");
        var build = web.Annotations.OfType<DockerfileBuildAnnotation>().ShouldHaveSingleItem($"Published, '{Web}' should be built from one Dockerfile.");
        return build.BuildArguments;
    }

    [Theory]
    [InlineData(PublishedAppHost.Staging)]
    [InlineData(PublishedAppHost.Production)]
    public async Task Published_the_edge_carries_the_web_build_in_wwwroot(string environment)
    {
        await using var builder = await PublishedAppHost.ModelAsync(environment, TestContext.Current.CancellationToken);

        var host = builder.Resources.Single(resource => resource.Name == "host");
        var copies = host.Annotations.OfType<ContainerFilesDestinationAnnotation>()
            .Select(copy => $"{copy.Source.Name} -> {copy.DestinationPath}")
            .ToList();
        copies.ShouldBe(
            [$"{Web} -> ./wwwroot"],
            $"Published ({environment}), the edge's image should carry the web build in ./wwwroot (host.PublishWithContainerFiles(web, \"./wwwroot\")); it copies: [{string.Join(", ", copies)}]");
    }

    /// <summary>
    /// The security review of #114 (PR-F): published, index.html's Content-Security-Policy lets the browser upload to blob
    /// storage by its origin, which the edge reads from <c>Edge:BlobEndpoint</c>; the AppHost hands it the storage account's
    /// blob endpoint, or every upload is refused in the browser.
    /// </summary>
    [Theory]
    [InlineData(PublishedAppHost.Staging)]
    [InlineData(PublishedAppHost.Production)]
    public async Task Published_the_edge_is_given_blob_storages_endpoint(string environment)
    {
        await using var builder = await PublishedAppHost.ModelAsync(environment, TestContext.Current.CancellationToken);
        var storage = builder.Resources.OfType<AzureStorageResource>().ShouldHaveSingleItem("Published, there should be one storage account.");
        var host = builder.Resources.Single(resource => resource.Name == "host");

        var variables = await EnvironmentAsync(builder, host);

        variables.ShouldContainKey(
            "Edge__BlobEndpoint",
            $"Published ({environment}), the edge is given no Edge__BlobEndpoint: index.html's Content-Security-Policy would refuse the browser's uploads to blob storage. Its environment: {string.Join(", ", variables.Keys.Order(StringComparer.Ordinal))}");
        var endpoint = variables["Edge__BlobEndpoint"].ShouldBeAssignableTo<IManifestExpressionProvider>($"Published ({environment}), Edge__BlobEndpoint should be the storage account's blob endpoint, an output Bicep resolves; it is {variables["Edge__BlobEndpoint"]}.");
        endpoint.ValueExpression.ShouldBe(
            storage.BlobEndpoint.ValueExpression,
            $"Published ({environment}), Edge__BlobEndpoint should be {storage.Name}'s blob endpoint.");
    }

    /// <summary>
    /// #612: the app's sidebar names the build it runs, the commit and the time of the deploy, which deploy.yml sets as
    /// WEB_BUILD_COMMIT and WEB_BUILD_TIME; published, the AppHost passes each to web/Dockerfile as a build argument.
    /// </summary>
    [Fact]
    public async Task Published_web_is_built_with_the_deploys_commit_and_time()
    {
        var commit = "a1b2c3d4e5f60718293a4b5c6d7e8f9012345678";
        var time = "2026-12-05T14:32:00Z";
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["WEB_BUILD_COMMIT"] = commit,
            ["WEB_BUILD_TIME"] = time,
        };
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            settings,
            TestContext.Current.CancellationToken);

        var arguments = WebBuildArguments(builder);

        arguments.ShouldContainKeyAndValue(
            "WEB_BUILD_COMMIT",
            commit,
            "Published, web/Dockerfile should be given the deploy's commit.");
        arguments.ShouldContainKeyAndValue(
            "WEB_BUILD_TIME",
            time,
            "Published, web/Dockerfile should be given the deploy's time.");
    }

    [Fact]
    public async Task Published_without_a_commit_and_time_web_is_built_without_them()
    {
        var settings = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["WEB_BUILD_COMMIT"] = " ",
            ["WEB_BUILD_TIME"] = string.Empty,
        };
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            settings,
            TestContext.Current.CancellationToken);

        var arguments = WebBuildArguments(builder);

        arguments.Keys.ShouldNotContain(
            "WEB_BUILD_COMMIT",
            "A blank commit should leave web/Dockerfile's default, none.");
        arguments.Keys.ShouldNotContain(
            "WEB_BUILD_TIME",
            "A blank time should leave web/Dockerfile's default, none.");
    }

    [Fact]
    public async Task Published_web_is_built_but_is_no_container_app()
    {
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);
        var web = builder.Resources.SingleOrDefault(resource => resource.Name == Web);
        web.ShouldNotBeNull($"Published, there is no resource '{Web}': the web app is not built, so the edge has nothing to serve.");
        var build = web.Annotations.OfType<DockerfileBuildAnnotation>().ShouldHaveSingleItem($"Published, '{Web}' should be built from one Dockerfile.");
        build.DockerfilePath.ShouldBe(
            Path.Combine(RepositoryRoot, "web", "Dockerfile"),
            "The web image should be built from the project's own web/Dockerfile.");
        Path.TrimEndingDirectorySeparator(build.ContextPath).ShouldBe(
            Path.Combine(RepositoryRoot, "web"),
            "The web image's context should be the pnpm workspace, web/, which holds its lockfile.");
        build.HasEntrypoint.ShouldBeFalse($"'{Web}' is only built: an image with an entrypoint is published as a Container App.");

        var bicep = await PublishedAppHost.PublishAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);

        bicep.ContainerApps.Keys.ShouldNotContain(
            Web,
            $"'{Web}' is published as a Container App; it should only be built for the edge's image.");
        bicep.Files.Keys.Where(path => path.StartsWith(
            $"{Web}/",
            StringComparison.Ordinal)).ShouldBeEmpty($"Publishing wrote a module for '{Web}'.");
    }

    [Fact]
    public async Task The_web_image_holds_the_workspace_build_where_the_edge_copies_it_from()
    {
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);
        var dockerfilePath = Path.Combine(RepositoryRoot, "web", "Dockerfile");
        File.Exists(dockerfilePath).ShouldBeTrue("There is no web/Dockerfile.");
        var dockerfile = await File.ReadAllTextAsync(dockerfilePath, TestContext.Current.CancellationToken);
        var web = builder.Resources.SingleOrDefault(resource => resource.Name == Web);
        web.ShouldNotBeNull($"Published, there is no resource '{Web}'.");
        var source = web.Annotations.OfType<ContainerFilesSourceAnnotation>().ShouldHaveSingleItem($"'{Web}' should name the one folder of its image the edge copies.").SourcePath;

        dockerfile.ShouldContain(
            "pnpm-lock.yaml",
            Case.Sensitive,
            "web/Dockerfile should copy the workspace's lockfile.");
        dockerfile.ShouldMatch(
            @"pnpm install --frozen-lockfile",
            "web/Dockerfile should install exactly what the lockfile names.");
        var stages = FromLine().Matches(dockerfile).Select(match => match.Groups["image"].Value).ToList();
        stages.LastOrDefault().ShouldBe(
            "scratch",
            $"web/Dockerfile's last stage should hold the build output alone (FROM scratch); its stages: [{string.Join(", ", stages)}]");
        var lastStage = dockerfile[FromLine().Matches(dockerfile)[^1].Index..];
        CopyDestination().Matches(lastStage).Select(match => match.Groups["destination"].Value.TrimEnd('/')).ShouldContain(
            source.TrimEnd('/'),
            $"web/Dockerfile's last stage should COPY the build to {source}, where the edge copies it from.");
        dockerfile.ShouldNotContain(
            "NODE_EXTRA_CA_CERTS",
            Case.Sensitive,
            "web/Dockerfile trusts an extra CA: that was the D0 spike's sandbox, not the project's build.");
        dockerfile.ShouldNotContain(
            ".crt",
            Case.Sensitive,
            "web/Dockerfile copies a certificate: that was the D0 spike's sandbox, not the project's build.");

        var ignorePath = Path.Combine(RepositoryRoot, "web", ".dockerignore");
        File.Exists(ignorePath).ShouldBeTrue("There is no web/.dockerignore: node_modules would be sent as the web image's context.");
        var ignored = (await File.ReadAllLinesAsync(
            ignorePath,
            TestContext.Current.CancellationToken)).Select(line => line.Trim()).ToList();
        ignored.ShouldContain("**/node_modules", "web/.dockerignore should leave out every node_modules.");
        ignored.ShouldContain("**/dist", "web/.dockerignore should leave out every earlier build.");
    }

    /// <summary>
    /// The security review of #114 (PR-D): the web build runs in a base image a tag alone could move to one nobody reviewed,
    /// so every stage but the empty last one starts from its image by tag and digest, which Dependabot keeps current.
    /// </summary>
    [Fact]
    public async Task The_web_images_stages_start_from_a_digest()
    {
        var dockerfile = await File.ReadAllTextAsync(
            Path.Combine(RepositoryRoot, "web", "Dockerfile"),
            TestContext.Current.CancellationToken);

        var stages = FromLine().Matches(dockerfile).Select(match => match.Groups["image"].Value).Where(image => image != "scratch").ToList();

        stages.ShouldNotBeEmpty("web/Dockerfile has no stage that starts from an image.");
        stages.Where(stage => !PinnedImage().IsMatch(stage)).ShouldBeEmpty("Every FROM of web/Dockerfile but FROM scratch should name its image as <image>:<tag>@sha256:<64 hex characters>; a tag alone can be moved.");
    }

    [Fact]
    public async Task Dependabot_keeps_the_web_images_base_current()
    {
        var dependabot = await File.ReadAllTextAsync(
            Path.Combine(RepositoryRoot, ".github", "dependabot.yml"),
            TestContext.Current.CancellationToken);

        DockerForWeb().IsMatch(dependabot).ShouldBeTrue(".github/dependabot.yml has no entry 'package-ecosystem: docker' with 'directory: /web': web/Dockerfile's base image would never be updated (AGENTS.md: a new ecosystem gets its own entry).");
    }

    [Fact]
    public async Task Run_mode_keeps_the_dev_server_on_5173()
    {
        await using var builder = await RunModeAsync();

        var web = builder.Resources.OfType<ExecutableResource>().SingleOrDefault(resource => resource.Name == Web);
        web.ShouldNotBeNull($"Run mode has no dev server '{Web}'.");
        Path.TrimEndingDirectorySeparator(web.WorkingDirectory).ShouldBe(
            Path.Combine(RepositoryRoot, "web", "app"),
            "In run mode the dev server runs in web/app.");
        web.Annotations.OfType<EndpointAnnotation>().Single(endpoint => endpoint.Name == "http").Port.ShouldBe(
            5173,
            "OIDC redirect URIs name port 5173.");
        var waitsFor = web.Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name).ToList();
        waitsFor.ShouldContain("host", "The dev server proxies /api to the edge and waits for it.");
        waitsFor.ShouldContain("keycloak", "The dev server waits for the identity provider the app signs in with.");
        builder.Resources.Single(resource => resource.Name == "host").Annotations.OfType<ContainerFilesDestinationAnnotation>()
            .ShouldBeEmpty("In run mode the dev server serves the web app; the edge carries no build.");
    }

    [Fact]
    public async Task Run_mode_hands_the_web_app_no_identity_provider_at_build_time()
    {
        await using var builder = await RunModeAsync();
        var web = builder.Resources.OfType<ExecutableResource>().Single(resource => resource.Name == Web);

        var context = new EnvironmentCallbackContext(
            builder.ExecutionContext,
            web,
            cancellationToken: TestContext.Current.CancellationToken);
        foreach (var callback in web.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        context.EnvironmentVariables.Keys.ShouldNotContain(
            "VITE_OIDC_AUTHORITY",
            "The web app reads its identity provider from the edge's /config.json at runtime; VITE_OIDC_AUTHORITY should be gone from the AppHost.");
    }

    /// <summary>
    /// #616 (T9, D10): the assistant's tools call the owning modules' endpoints through the edge with the caller's token, so
    /// its service is given the edge's address by service discovery, <c>http://host</c>, as its project asks with
    /// <c>&lt;ActsThroughTheEdge&gt;true&lt;/ActsThroughTheEdge&gt;</c>; no other service is. It does not wait for the edge,
    /// which waits for every service.
    /// </summary>
    [Fact]
    public async Task Only_a_service_that_acts_through_the_edge_is_given_the_edges_address()
    {
        await using var builder = await RunModeAsync();
        var services = PublishedAppHost.Services(builder);
        var assistant = services.SingleOrDefault(service => service.Name == Assistant);
        assistant.ShouldNotBeNull($"Run mode has no service '{Assistant}'.");

        var assistantVariables = await EnvironmentAsync(builder, assistant);

        assistantVariables.ShouldContainKey(
            EdgeAddress,
            $"'{Assistant}' is not given the edge's address ({EdgeAddress}): its tools cannot call the owning modules through the edge. Its environment: {string.Join(", ", assistantVariables.Keys.Order(StringComparer.Ordinal))}");
        ServiceHostMail.ActsThroughTheEdge(assistant.GetProjectMetadata().ProjectPath).ShouldBeTrue($"'{Assistant}''s project should say <ActsThroughTheEdge>true</ActsThroughTheEdge>.");
        assistant.Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name).ShouldNotContain(
            "host",
            $"'{Assistant}' waits for the edge, which waits for every service: neither would start.");
        List<string> problems = [];
        foreach (var service in services)
        {
            var actsThroughTheEdge = ServiceHostMail.ActsThroughTheEdge(service.GetProjectMetadata().ProjectPath);
            var variables = await EnvironmentAsync(builder, service);
            List<string> edge = [.. variables.Keys.Where(name => name.StartsWith(
                "services__host__",
                StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
            if (actsThroughTheEdge && !edge.Contains(EdgeAddress))
            {
                problems.Add($"'{service.Name}' says <ActsThroughTheEdge>true</ActsThroughTheEdge> and is not given {EdgeAddress}.");
            }

            if (!actsThroughTheEdge && edge.Count > 0)
            {
                problems.Add($"'{service.Name}' does not act through the edge and is given its address: {string.Join(", ", edge)}.");
            }
        }

        problems.ShouldBeEmpty();
    }

    /// <summary>
    /// #616 (T9, D10, review round 3): published, the assistant's container app is given the edge's address as Aspire writes
    /// it for a reference to the edge, <c>https://host.&lt;default domain&gt;</c>: the edge has external ingress, so that is its
    /// Container Apps FQDN, and a call from inside the environment stays inside it; <c>host.internal.</c> names an app with
    /// internal ingress only. The edge's reference to every service and the assistant's to the edge publish without a cycle.
    /// </summary>
    [Theory]
    [InlineData(PublishedAppHost.Staging)]
    [InlineData(PublishedAppHost.Production)]
    public async Task Published_the_assistant_is_given_the_edges_address(string environment)
    {
        var bicep = await PublishedAppHost.PublishAsync(environment, TestContext.Current.CancellationToken);

        bicep.ContainerApps.ShouldContainKey(Assistant);
        var main = PublishedBicep.Objects(PublishedBicep.Array(bicep.ContainerApps[Assistant], "containers"))
            .Single(container => PublishedBicep.Property(container, "name") == Assistant);
        var variables = PublishedBicep.EnvironmentOf(main).ToList();
        var address = variables.SingleOrDefault(entry => entry.Name == EdgeAddress);
        address.ShouldNotBeNull($"Published ({environment}), '{Assistant}' is not given the edge's address ({EdgeAddress}).");
        var aspires = variables.SingleOrDefault(entry => entry.Name == EdgeSecureAddress);
        aspires.ShouldNotBeNull($"Published ({environment}), '{Assistant}' is not given Aspire's own address for the edge ({EdgeSecureAddress}).");
        Flatten(aspires.Value).ShouldBe(
            $"https://host.{DefaultDomain}",
            $"Published ({environment}), Aspire's reference to the edge should name its external-ingress FQDN.");
        Flatten(address.Value).ShouldBe(
            $"https://host.{DefaultDomain}",
            $"Published ({environment}), '{Assistant}' should reach the edge at the address Aspire writes for a reference to it ({EdgeSecureAddress}), its external-ingress FQDN; host.internal. names an app with internal ingress only.");
    }

    /// <summary>A Bicep value with its interpolations unwrapped: <c>${'x'}</c> becomes <c>x</c>.</summary>
    private static string Flatten(string value) => value.Replace(
        "${'",
        string.Empty,
        StringComparison.Ordinal).Replace("'}", string.Empty, StringComparison.Ordinal);

    /// <summary>The resource's environment as the model sets it, values unresolved.</summary>
    private static async Task<Dictionary<string, object>> EnvironmentAsync(
        IDistributedApplicationTestingBuilder builder,
        IResource resource)
    {
        var context = new EnvironmentCallbackContext(
            builder.ExecutionContext,
            resource,
            cancellationToken: TestContext.Current.CancellationToken);
        foreach (var callback in resource.Annotations.OfType<EnvironmentCallbackAnnotation>())
        {
            await callback.Callback(context);
        }

        return context.EnvironmentVariables;
    }

    private static async Task<IDistributedApplicationTestingBuilder> RunModeAsync()
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(ModelTimeout);
        return await DistributedApplicationTestingBuilder.CreateAsync<Projects.AppHost>(timeout.Token);
    }

    [GeneratedRegex(@"^FROM\s+(?:--\S+\s+)*(?<image>\S+)", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex FromLine();

    /// <summary>An image named by its tag and its digest: <c>name:tag@sha256:&lt;64 hex characters&gt;</c>.</summary>
    [GeneratedRegex(@"^[^\s@]+:[^\s@/]+@sha256:[0-9a-f]{64}$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PinnedImage();

    [GeneratedRegex(@"^COPY\s+(?:--\S+\s+)*\S+\s+(?<destination>\S+)\s*$", RegexOptions.Multiline, matchTimeoutMilliseconds: 1000)]
    private static partial Regex CopyDestination();

    [GeneratedRegex(@"-\s*package-ecosystem:\s*docker\s*\n\s*directory:\s*/web\s*\n", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DockerForWeb();
}

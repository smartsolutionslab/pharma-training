using System.Reflection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

/// <summary>
/// A person a request marks <see cref="ChosenPersonAttribute"/> is one the caller names, so every endpoint that sends the
/// request (<c>.Sends&lt;TRequest&gt;()</c>) takes that person from its route, query, form or body: an endpoint whose only
/// source for the person is the caller's token makes it the caller's own, which is <see cref="ActingPersonAttribute"/>.
/// A chosen person at any depth of the request counts, found by the walk <see cref="ToolRequestsTakeTheActorFromTheCaller"/>
/// makes (the project's own types, through options, nullables, arrays, collections and dictionaries' values, each type
/// once), and is named by its path from the request (<c>Assignment.Learner</c>) and matched by its own name.
/// It reads the parameters and binding sources each service host's API descriptions give the endpoint, matching a
/// parameter (or a property of a body at any depth, each type once) by name, ignoring case and one trailing <c>Id</c>; a
/// header, a service, a <c>ClaimsPrincipal</c> or a type that binds itself does not count, and an endpoint left out of
/// the OpenAPI document cannot be read and fails. It shows the endpoint can take the person from the request, not that
/// its lambda does: review checks that. With no <see cref="ChosenPersonAttribute"/> in any module it starts no host.
/// </summary>
public sealed class ChosenPersonsComeFromTheRequest : IArchitectureRule
{
    private const string IdSuffix = "Id";

    private static readonly BindingSource[] RequestSources = [BindingSource.Path, BindingSource.Query, BindingSource.Form];

    public string Description => "Every endpoint that sends a request with a [ChosenPerson] takes that person from its route, query or body, never from the caller's token alone.";

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var chosen = model.ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Any(type => ChosenMembers(type).Count > 0);
        if (!chosen) return [];

        return [.. ServiceHostEntryPoints.All
            .SelectMany(entryPoint => Violations(
                entryPoint,
                Environments.Development).Concat(Violations(
                entryPoint,
                Environments.Production)))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>The violations among the given endpoints, each matched to its API description by its <see cref="SendsRequest"/> metadata.</summary>
    internal static IEnumerable<string> Violations(
        IReadOnlyList<Endpoint> endpoints,
        IReadOnlyList<ApiDescription> descriptions)
    {
        Ensure.That(endpoints).IsNotNull();
        Ensure.That(descriptions).IsNotNull();

        foreach (var endpoint in endpoints.OfType<RouteEndpoint>())
        {
            foreach (var sends in endpoint.Metadata.GetOrderedMetadata<SendsRequest>())
            {
                foreach (var (path, member, reason) in ChosenMembers(sends.Request))
                {
                    var description = descriptions.FirstOrDefault(candidate => candidate.ActionDescriptor.EndpointMetadata
                        .Any(metadata => ReferenceEquals(metadata, sends)));
                    var named = $"{Name(endpoint)} sends {sends.Request.Name}, whose {path} is [ChosenPerson(\"{reason}\")]";
                    if (description is null)
                    {
                        yield return $"{named}, but is left out of the OpenAPI document, so where it takes {member} from cannot be read: describe it.";
                    }
                    else if (!description.ParameterDescriptions.Any(parameter => TakesFromTheRequest(
                        parameter,
                        member)))
                    {
                        yield return $"{named}, but takes no {member} from its route, query or body: an endpoint that fills {member} from the caller's token makes it the caller's own, so mark it [ActingPerson]; otherwise bind it from the request.";
                    }
                }
            }
        }
    }

    private static List<string> Violations(
        Type entryPoint,
        string environment)
    {
        using var host = (IMappedHost)Activator.CreateInstance(
            typeof(MappedHost<>).MakeGenericType(entryPoint),
            environment)!;
        IReadOnlyList<Endpoint> endpoints = [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints];
        IReadOnlyList<ApiDescription> descriptions = [.. host.Services
            .GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)];
        return [.. Violations(
            endpoints,
            descriptions)];
    }

    /// <summary><c>GET /compliance/learners/{learner}</c>: the endpoint's methods and its route as written.</summary>
    private static string Name(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        var method = methods.Count == 0 ? "ANY" : string.Join(
            ',',
            methods);
        return $"{method} {endpoint.RoutePattern.RawText}";
    }

    private static bool TakesFromTheRequest(
        ApiParameterDescription parameter,
        string member)
    {
        if (RequestSources.Contains(parameter.Source))
        {
            return Matches(
                parameter.Name,
                member);
        }

        return parameter.Source == BindingSource.Body
            && parameter.Type is not null
            && Within(parameter.Type).Any(body => HasProperty(
                body,
                member,
                []));
    }

    /// <summary>Whether the type, or one of the project's own types it holds at any depth (each type once), has a property named like the member.</summary>
    private static bool HasProperty(
        Type type,
        string member,
        HashSet<Type> seen)
    {
        if (!seen.Add(type)) return false;

        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0))
        {
            if (Matches(
                property.Name,
                member))
            {
                return true;
            }

            if (Within(property.PropertyType).Where(ToolRequestsTakeTheActorFromTheCaller.IsOwn).Any(inner => HasProperty(
                inner,
                member,
                seen)))
            {
                return true;
            }
        }

        return false;
    }

    private static IEnumerable<Type> Within(Type type) => ToolRequestsTakeTheActorFromTheCaller.Within(type);

    /// <summary>Equal ignoring case once one trailing <c>Id</c> is taken off each: <c>Learner</c> matches <c>learner</c>, <c>learnerId</c> and <c>LearnerId</c>.</summary>
    private static bool Matches(
        string name,
        string member) =>
        string.Equals(
            WithoutId(name),
            WithoutId(member),
            StringComparison.OrdinalIgnoreCase);

    private static string WithoutId(string name)
    {
        var endsInId = name.Length > IdSuffix.Length && name.EndsWith(
            IdSuffix,
            StringComparison.Ordinal);
        return endsInId ? name[..^IdSuffix.Length] : name;
    }

    /// <summary>
    /// The request's members marked [ChosenPerson], on the property or on the constructor parameter of its name, at any
    /// depth as <see cref="ToolRequestsTakeTheActorFromTheCaller"/> walks it: each with its path from the request
    /// (<c>Learner</c>, <c>Assignment.Learner</c>), its own name and its reason.
    /// </summary>
    private static List<(string Path, string Member, string Reason)> ChosenMembers(Type request) =>
        [.. ToolRequestsTakeTheActorFromTheCaller.Members(request, request.Name, [], own: true)
            .Select(member => (member.Property, member.Path, Attribute: ToolRequestsTakeTheActorFromTheCaller.ChosenPersonOf(member.Property)))
            .Where(member => member.Attribute is not null)
            .Select(member => (member.Path[(request.Name.Length + 1)..], member.Property.Name, member.Attribute!.Reason))];

    private interface IMappedHost : IDisposable
    {
        IServiceProvider Services { get; }
    }

    /// <summary>
    /// The host with every endpoint mapped but nothing started, as <see cref="EveryAgentToolRequestHasAnEndpoint"/> maps
    /// it: no hosted service runs, so the configuration Aspire would provide only has to be present, never reachable.
    /// </summary>
    private sealed class MappedHost<TEntryPoint>(string environment) : WebApplicationFactory<TEntryPoint>, IMappedHost
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.UseSetting("ConnectionStrings:database", "Host=localhost;Database=unused");
            builder.UseSetting("ConnectionStrings:messaging", ServiceBusEmulator.ConnectionString());
            builder.UseSetting("Messaging:Subscription", "unused");
            builder.UseSetting("Authentication:Authority", "http://localhost/realms/unused");
            builder.UseSetting("ConnectionStrings:mail", "smtp://localhost");
            builder.UseSetting("Mail:From", "noreply@example.com");
            builder.UseSetting("Frontend:BaseUrl", "https://app.example");
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }
}

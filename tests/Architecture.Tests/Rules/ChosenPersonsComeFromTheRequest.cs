using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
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
/// once), and is named by its path from the request (<c>Assignment.Learner</c>).
/// It reads the parameters and binding sources each service host's API descriptions give the endpoint, matching a route,
/// query or form parameter by the member's own name, and a body by a trailing part of the member's path from the request
/// (<c>assignment.learner</c> or a flat <c>learner</c>, never <c>mentorship.learner</c>), each name ignoring
/// case and one trailing <c>Id</c> in any case; a
/// header, a service, a <c>ClaimsPrincipal</c> or a type that binds itself does not count, and an endpoint left out of
/// the OpenAPI document cannot be read and fails. It shows the endpoint can take the person from the request, not that
/// its lambda does: review checks that. With no <see cref="ChosenPersonAttribute"/> in any module it starts no host.
/// </summary>
public sealed class ChosenPersonsComeFromTheRequest : IArchitectureRule
{
    private const string IdSuffix = "Id";

    private static readonly BindingSource[] RequestSources = [BindingSource.Path, BindingSource.Query, BindingSource.Form];

    public string Description => "Every endpoint that sends a request with a [ChosenPerson] takes that person from its route, query or body, never from the caller's token alone.";

    public RuleScope Scope(ArchitectureModel model) =>
        ServiceHostEntryPoints.Scope.And(MappedHosts.EndpointsOf(model, ServiceHostEntryPoints.All));

    /// <summary>An endpoint that has only the caller's token to take the chosen person from.</summary>
    public RuleProbe Probe => RuleProbe.Planting(
        "src/Modules/Planted/Planted.Api/PlantedModule.cs",
        """
        using System.Security.Claims;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
        using SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;
        using Microsoft.AspNetCore.Builder;
        using Microsoft.AspNetCore.Routing;
        using Microsoft.Extensions.Configuration;
        using Microsoft.Extensions.DependencyInjection;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Api;

        public sealed class PlantedModule : IModule
        {
            public void AddServices(
                IServiceCollection services,
                IConfiguration configuration)
            {
            }

            public void MapEndpoints(IEndpointRouteBuilder endpoints) =>
                endpoints.MapGet("/planted", (ClaimsPrincipal caller) => "planted").Sends<PlantedQuery>();
        }
        """).With(
        "src/Modules/Planted/Planted.Application/PlantedQuery.cs",
        """
        using System;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
        using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

        namespace SmartSolutionsLab.PharmaTraining.Modules.Planted.Application;

        public sealed record PlantedQuery(
            [ChosenPerson("PlantedQueryHandler checks the caller")] Guid Learner) : IQuery<string>;
        """);

    public IEnumerable<string> Violations(ArchitectureModel model)
    {
        Ensure.That(model).IsNotNull();

        var chosen = model.ModuleAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Any(type => ChosenMembers(type).Count > 0);
        if (!chosen) return [];

        string[] environments = [Environments.Development, Environments.Production];
        return [.. environments
            .SelectMany(environment => model.HostsOf(ServiceHostEntryPoints.All, environment))
            .SelectMany(Violations)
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
                        path,
                        member)))
                    {
                        yield return $"{named}, but takes no {member} from its route, query or body: an endpoint that fills {member} from the caller's token makes it the caller's own, so mark it [ActingPerson]; otherwise bind it from the request.";
                    }
                }
            }
        }
    }

    private static List<string> Violations(IServiceProvider services)
    {
        IReadOnlyList<Endpoint> endpoints = [.. services.GetRequiredService<EndpointDataSource>().Endpoints];
        return [.. Violations(
            endpoints,
            DescriptionsOf(services))];
    }

    /// <summary>
    /// What the host's API explorer describes; for a host without one, as a <see cref="RuleProbe"/>'s is, what one
    /// describes of its endpoints.
    /// </summary>
    private static IReadOnlyList<ApiDescription> DescriptionsOf(IServiceProvider services)
    {
        var described = services.GetService<IApiDescriptionGroupCollectionProvider>();
        if (described is not null) return DescribedBy(described);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddEndpointsApiExplorer().AddSingleton(services.GetRequiredService<EndpointDataSource>());
        using var explorer = builder.Build();
        return DescribedBy(explorer.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>());
    }

    private static IReadOnlyList<ApiDescription> DescribedBy(IApiDescriptionGroupCollectionProvider described) =>
        [.. described.ApiDescriptionGroups.Items.SelectMany(group => group.Items)];

    /// <summary><c>GET /compliance/learners/{learner}</c>: the endpoint's methods and its route as written.</summary>
    private static string Name(RouteEndpoint endpoint)
    {
        var methods = endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? [];
        var method = methods.Count == 0 ? "ANY" : string.Join(
            ',',
            methods);
        return $"{method} {endpoint.RoutePattern.RawText}";
    }

    /// <summary>
    /// A route, query or form parameter named like the member, or a body holding the member at a trailing part of its path
    /// from the request: <c>Assignment.Learner</c> as <c>assignment.learner</c>, or as a flat body's <c>learner</c> the
    /// endpoint builds the assignment from. A learner elsewhere in the body (<c>mentorship.learner</c>) does not count.
    /// </summary>
    private static bool TakesFromTheRequest(
        ApiParameterDescription parameter,
        string path,
        string member)
    {
        if (RequestSources.Contains(parameter.Source))
        {
            return Matches(
                parameter.Name,
                member);
        }

        var segments = path.Split('.');
        return parameter.Source == BindingSource.Body
            && parameter.Type is not null
            && Within(parameter.Type).Any(body => HoldsATrailingPart(body, segments));
    }

    /// <summary>Whether the body has, from its root, the whole path or a trailing part of it (<c>Learner</c> of <c>Assignment.Learner</c>).</summary>
    private static bool HoldsATrailingPart(
        Type body,
        string[] segments) =>
        Enumerable.Range(0, segments.Length).Any(start => HasPath(body, segments.AsSpan(start)));

    /// <summary>Whether the type has a property named like the path's first segment, and its value, through options and collections, the rest.</summary>
    private static bool HasPath(
        Type type,
        ReadOnlySpan<string> path)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(property => property.GetIndexParameters().Length == 0))
        {
            if (!Matches(property.Name, path[0])) continue;

            if (path.Length == 1) return true;

            foreach (var inner in Within(property.PropertyType).Where(ToolRequestsTakeTheActorFromTheCaller.IsOwn))
            {
                if (HasPath(inner, path[1..])) return true;
            }
        }

        return false;
    }

    private static IEnumerable<Type> Within(Type type) => ToolRequestsTakeTheActorFromTheCaller.Within(type);

    /// <summary>Equal ignoring case once one trailing <c>Id</c>, in any case, is taken off each: <c>Learner</c> matches <c>learner</c>, <c>learnerId</c> and <c>learnerID</c>.</summary>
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
            StringComparison.OrdinalIgnoreCase);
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
}

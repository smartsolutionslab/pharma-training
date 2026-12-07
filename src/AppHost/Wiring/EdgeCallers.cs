using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace Aspire.Hosting;

/// <summary>
/// A service that calls other modules' endpoints through the edge, as the caller (<c>&lt;ActsThroughTheEdge&gt;</c>,
/// #616 D10): it reads the edge's address by service discovery, <c>services__host__http__0</c>. In run mode that is the
/// edge's endpoint; published, the edge's internal address, <c>https://host.internal.&lt;the environment's default
/// domain&gt;</c>, so the call stays inside the environment, where the reference alone would name the public one. Neither
/// waits for the edge, which waits for every service, and the published address is built from the environment's output,
/// not from the edge's app, so the edge's references to the services make no cycle.
/// </summary>
public static class EdgeCallers
{
    extension(IResourceBuilder<DotnetProjectResource> service)
    {
        /// <summary>Gives the service the edge's address, without waiting for it.</summary>
        public IResourceBuilder<DotnetProjectResource> ReachesTheEdge(IResourceBuilder<DotnetProjectResource> edge)
        {
            ArgumentNullException.ThrowIfNull(service);
            ArgumentNullException.ThrowIfNull(edge);

            service.WithReference(edge);
            if (!service.ApplicationBuilder.ExecutionContext.IsPublishMode) return service;

            return service.WithEnvironment($"services__{edge.Resource.Name}__http__0", InternalAddress(edge));
        }
    }

    /// <summary>The internal address of a published app, <c>https://&lt;app&gt;.internal.&lt;default domain&gt;</c>.</summary>
    private static ReferenceExpression InternalAddress(IResourceBuilder<DotnetProjectResource> app)
    {
        var expression = new ReferenceExpressionBuilder();
        expression.AppendLiteral($"https://{app.Resource.Name}.internal.");
        expression.AppendValueProvider(PublicAddresses.DefaultDomain(app.ApplicationBuilder));
        return expression.Build();
    }
}

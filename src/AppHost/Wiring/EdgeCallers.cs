using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Dotnet;

namespace Aspire.Hosting;

/// <summary>
/// A service that calls other modules' endpoints through the edge, as the caller (<c>&lt;ActsThroughTheEdge&gt;</c>,
/// #616 D10): it reads the edge's address by service discovery, <c>services__host__http__0</c>. In run mode that is the
/// edge's endpoint; published, the edge's own Container Apps FQDN, <c>https://host.&lt;the environment's default
/// domain&gt;</c>, the address Aspire's reference writes as <c>services__host__https__0</c>: the edge has external
/// ingress, so that is its FQDN, and a call from an app of the same environment stays inside it (<c>host.internal.</c>
/// names an app with internal ingress only), where the reference alone would give <c>services__host__http__0</c> the
/// edge's <c>http</c> address. Neither waits for the edge, which waits for every service, and the published address is
/// built from the environment's output, not from the edge's app, so the edge's references to the services make no cycle.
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

            return service.WithEnvironment($"services__{edge.Resource.Name}__http__0", OwnAddress(edge));
        }
    }

    /// <summary>The FQDN of a published app with external ingress, <c>https://&lt;app&gt;.&lt;default domain&gt;</c>.</summary>
    private static ReferenceExpression OwnAddress(IResourceBuilder<DotnetProjectResource> app)
    {
        var expression = new ReferenceExpressionBuilder();
        expression.AppendLiteral($"https://{app.Resource.Name}.");
        expression.AppendValueProvider(PublicAddresses.DefaultDomain(app.ApplicationBuilder));
        return expression.Build();
    }
}

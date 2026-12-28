using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server (<see cref="EndpointTestHost"/>), with the real handlers over an in-memory
/// store. It answers what a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class CatalogHost : EndpointTestHost
{
    private CatalogHost(WebApplication app)
        : base(app, "Emma Editor")
    {
    }

    public static async Task<CatalogHost> StartAsync(CancellationToken cancellationToken)
    {
        var app = await StartApplicationAsync(
            services => services
                .AddCatalogApplication()
                .AddCatalogApi()
                .AddSingleton<ICourseVersionStore>(new InMemoryCourseVersionStore())
                .AddSingleton(Substitute.For<IBlobUrls>()),
            endpoints => new CatalogModule().MapEndpoints(endpoints),
            cancellationToken);
        return new CatalogHost(app);
    }

    /// <summary>Gets the path as the person, or as a token naming none where <paramref name="subject"/> is null.</summary>
    public Task<Answer> GetAsync(
        string path,
        Guid? subject,
        CancellationToken cancellationToken) =>
        AnswerAsync(HttpMethod.Get, path, null, subject, null, cancellationToken);
}

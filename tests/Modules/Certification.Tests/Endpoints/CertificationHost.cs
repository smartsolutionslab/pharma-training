using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Exports;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Retention;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server (<see cref="EndpointTestHost"/>), with the real handlers over in-memory
/// stores. It answers what a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class CertificationHost : EndpointTestHost
{
    private CertificationHost(WebApplication app)
        : base(app, "Emma Editor")
    {
    }

    public static async Task<CertificationHost> StartAsync(CancellationToken cancellationToken)
    {
        var memberships = new InMemoryMembershipStore();
        var certificates = new InMemoryCertificateStore(memberships);
        var limits = CertificationVerificationLimits.From(new ConfigurationBuilder().Build());
        var app = await StartApplicationAsync(
            services => services
                .AddCertificationApplication()
                .AddCertificationApi()
                .AddUserRateLimit(limits)
                .AddSingleton(TimeProvider.System)
                .AddSingleton<IMembershipStore>(memberships)
                .AddSingleton<ICertificateStore>(certificates)
                .AddSingleton<IPharmacyRetentionStore>(new InMemoryPharmacyRetentionStore())
                .AddSingleton<IBlobReads>(new InMemoryBlobReads())
                .AddSingleton(Substitute.For<IBlobUrls>()),
            endpoints => new CertificationModule().MapEndpoints(endpoints),
            cancellationToken);
        return new CertificationHost(app);
    }

    /// <summary>Sends the request as the person, or as a token naming none where <paramref name="subject"/> is null.</summary>
    public Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        Guid? subject,
        CancellationToken cancellationToken) =>
        AnswerAsync(method, path, body, subject, null, cancellationToken);
}

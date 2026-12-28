using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Pharmacies;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server (<see cref="EndpointTestHost"/>), with the real handlers over an in-memory
/// store. It answers what a caller sees of a request the endpoint cannot bind.
/// </summary>
public sealed class OrganisationHost : EndpointTestHost
{
    private OrganisationHost(WebApplication app)
        : base(app, "Emma Editor")
    {
    }

    public static async Task<OrganisationHost> StartAsync(CancellationToken cancellationToken)
    {
        var store = new InMemoryPharmacyStore();
        var limits = OrganisationLimits.AcceptFrom(new ConfigurationBuilder().Build());
        var clock = new FakeDatabaseClock(TimeProvider.System);
        var app = await StartApplicationAsync(
            services => services
                .AddOrganisationApplication()
                .AddOrganisationApi()
                .AddUserRateLimit(limits)
                .AddSingleton(TimeProvider.System)
                .AddSingleton(InvitationMailLimits.Default)
                .AddSingleton(RecipientAndSenderMailLimits.Default)
                .AddSingleton(ErasureAlertSettings.Default)
                .AddSingleton<IDatabaseClock>(clock)
                .AddSingleton<IPharmacyStore>(store)
                .AddSingleton<IErasureStore>(store)
                .AddSingleton<IInvitationRecipientStore>(store)
                .AddSingleton<IInvitationSenderStore>(store)
                .AddSingleton<IOrganisationUnitOfWork>(store)
                .AddSingleton(Substitute.For<IAccounts>()),
            endpoints => new OrganisationModule().MapEndpoints(endpoints),
            cancellationToken);
        return new OrganisationHost(app);
    }

    /// <summary>
    /// Sends the request as the person, or as a token naming none where <paramref name="subject"/> is null, holding the
    /// realm role where one is given.
    /// </summary>
    public Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        Guid? subject,
        string? role,
        CancellationToken cancellationToken) =>
        AnswerAsync(method, path, body, subject, role, cancellationToken);
}

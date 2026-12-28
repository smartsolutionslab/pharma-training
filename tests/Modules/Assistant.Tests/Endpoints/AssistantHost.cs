using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Endpoints;

/// <summary>
/// The module's endpoints on a loopback server (<see cref="EndpointTestHost"/>), with the real handlers. Compliance knows
/// no pharmacy, and the model answers every question with one word. It answers what a caller sees of a request the
/// endpoint cannot bind.
/// </summary>
public sealed class AssistantHost : EndpointTestHost
{
    private readonly FakeChatClient model;

    private AssistantHost(
        WebApplication app,
        FakeChatClient model)
        : base(app, "Emma Editor")
    {
        this.model = model;
    }

    public static async Task<AssistantHost> StartAsync(CancellationToken cancellationToken)
    {
        var model = new FakeChatClient("Gern.");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:database"] = "Host=localhost" })
            .Build();
        var assignments = Substitute.For<IMyAssignments>();
        assignments.ListOpenCoursesAsync(default!, default!, default!, cancellationToken)
            .ReturnsForAnyArgs(new Result<PagedResult<AssistantOpenCourseDto>>(AssistantFailures.ModuleNotFound()));
        var compliance = Substitute.For<ITeamCompliance>();
        compliance.ListOverdueCoursesAsync(default!, default!, default!, cancellationToken)
            .ReturnsForAnyArgs(new Result<AssistantTeamOverdueDto>(AssistantFailures.ModuleNotFound()));
        var members = Substitute.For<IPharmacyMembers>();
        members.ListMembersAsync(default!, default!, default!, cancellationToken)
            .ReturnsForAnyArgs(new Result<PagedResult<PharmacyMember>>(AssistantFailures.ModuleNotFound()));
        var app = await StartApplicationAsync(
            services =>
            {
                services
                    .AddSingleton<IChatClient>(model)
                    .AddSingleton(TimeProvider.System);
                new AssistantModule().AddServices(services, configuration);
                services
                    .AddSingleton(assignments)
                    .AddSingleton(compliance)
                    .AddSingleton(members)
                    .AddSingleton(Substitute.For<ICourseContent>());
            },
            endpoints => new AssistantModule().MapEndpoints(endpoints),
            cancellationToken);
        return new AssistantHost(app, model);
    }

    /// <summary>Sends the request as a signed-in person.</summary>
    public Task<Answer> SendAsync(
        HttpMethod method,
        string path,
        string? body,
        CancellationToken cancellationToken) =>
        AnswerAsync(method, path, body, Guid.CreateVersion7(), null, cancellationToken);

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        model.Dispose();
    }
}

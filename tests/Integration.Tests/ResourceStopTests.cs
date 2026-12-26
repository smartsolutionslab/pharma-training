using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// #647: Aspire's stop command can answer "Failed to stop resource" for a service that is still shutting down and ends a
/// moment later. <see cref="ResourceStop"/> therefore waits until the resource has ended, and fails only for one that does
/// not. A resource of its own stands in for the service, with a stop command that gives up at once; the application is
/// built and never started.
/// </summary>
[Trait("Scope", "Platform")]
public class ResourceStopTests
{
    private const string Service = "slow-to-stop";

    private const string GaveUp = "Failed to stop resource 'slow-to-stop'.";

    [Fact]
    public async Task A_service_that_ends_after_the_stop_command_gave_up_has_stopped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var givingUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = await BuildAsync(givingUp, cancellationToken);

        var stopping = app.StopResourceAsync(Service, ResourceStop.Limit, cancellationToken);
        await Task.WhenAny(givingUp.Task, stopping);
        await PublishAsync(app.ResourceNotifications, Resource(app.Services), KnownResourceStates.Finished);

        await stopping;
    }

    [Fact]
    public async Task A_service_that_never_ends_fails_naming_the_commands_answer_and_its_last_state()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var app = await BuildAsync(new TaskCompletionSource(), cancellationToken);

        var thrown = await Should.ThrowAsync<TimeoutException>(() => app.StopResourceAsync(
            Service,
            TimeSpan.FromMilliseconds(200),
            cancellationToken));

        thrown.Message.ShouldStartWith("slow-to-stop did not stop", Case.Sensitive);
        thrown.Message.ShouldContain($"state: {KnownResourceStates.Stopping}", Case.Sensitive);
        thrown.Message.ShouldContain(GaveUp, Case.Sensitive);
    }

    /// <summary>An application whose one service runs and answers a stop as Aspire does when it gives up: a failure, the service still stopping.</summary>
    private static async Task<DistributedApplication> BuildAsync(
        TaskCompletionSource givingUp,
        CancellationToken cancellationToken)
    {
        var builder = DistributedApplicationTestingBuilder.Create();
        builder.AddExecutable(Service, "never-started", ".").WithCommand(
            KnownResourceCommands.StopCommand,
            "Stop",
            async context =>
            {
                await PublishAsync(
                    context.Services.GetRequiredService<ResourceNotificationService>(),
                    Resource(context.Services),
                    KnownResourceStates.Stopping);
                givingUp.SetResult();
                return new ExecuteCommandResult { Success = false, Message = GaveUp };
            });

        var app = await builder.BuildAsync(cancellationToken);
        await PublishAsync(app.ResourceNotifications, Resource(app.Services), KnownResourceStates.Running);
        return app;
    }

    private static IResource Resource(IServiceProvider services) => services
        .GetRequiredService<DistributedApplicationModel>()
        .Resources
        .Single(resource => resource.Name == Service);

    private static Task PublishAsync(
        ResourceNotificationService notifications,
        IResource resource,
        string state) => notifications.PublishUpdateAsync(resource, snapshot => snapshot with { State = state });
}

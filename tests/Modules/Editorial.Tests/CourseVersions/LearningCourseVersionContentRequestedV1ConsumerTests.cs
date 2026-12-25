using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReleaseCourseVersionContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// #547: Learning found its claim check expired and asked for the version's content again (docs/adr/0054); Editorial
/// dispatches <see cref="ReleaseCourseVersionContent"/> for that version, every time it is asked, and refuses a request
/// without a version by its name before dispatching anything.
/// </summary>
public class LearningCourseVersionContentRequestedV1ConsumerTests
{
    private readonly IDispatcher dispatcher = Substitute.For<IDispatcher>();

    public LearningCourseVersionContentRequestedV1ConsumerTests()
    {
        dispatcher.SendAsync(Arg.Any<ICommand<Result<Unit, ApiError>>>(), Arg.Any<CancellationToken>())
            .Returns(Result<Unit, ApiError>.Success(Unit.Value));
    }

    [Fact]
    public async Task A_request_dispatches_the_release_of_the_version_it_names()
    {
        var version = Guid.CreateVersion7();

        await new LearningCourseVersionContentRequestedV1Consumer(dispatcher).HandleAsync(
            Requested(version),
            TestContext.Current.CancellationToken);

        await dispatcher.Received(1).SendAsync(
            Arg.Is<ICommand<Result<Unit, ApiError>>>(command => command is ReleaseCourseVersionContent && ((ReleaseCourseVersionContent)command).Version == CourseVersionId.From(version)),
            Arg.Any<CancellationToken>());
        dispatcher.ReceivedCalls().Count().ShouldBe(1);
    }

    [Fact]
    public async Task A_request_made_twice_dispatches_the_release_twice()
    {
        var consumer = new LearningCourseVersionContentRequestedV1Consumer(dispatcher);
        var requested = Requested(Guid.CreateVersion7());

        await consumer.HandleAsync(requested, TestContext.Current.CancellationToken);
        await consumer.HandleAsync(requested, TestContext.Current.CancellationToken);

        await dispatcher.Received(2).SendAsync(
            Arg.Any<ICommand<Result<Unit, ApiError>>>(),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_request_without_a_version_is_refused_by_its_name_and_nothing_dispatched()
    {
        var refused = await Should.ThrowAsync<GuardException>(() =>
            new LearningCourseVersionContentRequestedV1Consumer(dispatcher).HandleAsync(
                Requested(Guid.Empty),
                TestContext.Current.CancellationToken));

        refused.ParamName.ShouldBe(nameof(LearningCourseVersionContentRequestedV1.CourseVersionId));
        dispatcher.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_release_that_fails_throws_with_its_code_so_the_request_is_retried()
    {
        var version = Guid.CreateVersion7();
        ApiError refusal = new ReleaseRefused();
        dispatcher.SendAsync(Arg.Any<ICommand<Result<Unit, ApiError>>>(), Arg.Any<CancellationToken>())
            .Returns(Result<Unit, ApiError>.Failure(refusal));

        var thrown = await Should.ThrowAsync<InvalidOperationException>(() =>
            new LearningCourseVersionContentRequestedV1Consumer(dispatcher).HandleAsync(
                Requested(version),
                TestContext.Current.CancellationToken));

        thrown.Message.ShouldBe($"Releasing course version {version:D} failed: tests.release-refused.");
    }

    /// <summary>What a dispatcher nobody set up answers: neither a value nor an error, and never a release that worked.</summary>
    [Fact]
    public async Task A_release_that_answers_nothing_is_no_success()
    {
        dispatcher.SendAsync(Arg.Any<ICommand<Result<Unit, ApiError>>>(), Arg.Any<CancellationToken>())
            .Returns(default(Result<Unit, ApiError>));

        await Should.ThrowAsync<InvalidOperationException>(() =>
            new LearningCourseVersionContentRequestedV1Consumer(dispatcher).HandleAsync(
                Requested(Guid.CreateVersion7()),
                TestContext.Current.CancellationToken));
    }

    private static LearningCourseVersionContentRequestedV1 Requested(Guid version) =>
        new(version)
        {
            Metadata = new EventMetadata(
                Guid.CreateVersion7(),
                new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero))
        };
}

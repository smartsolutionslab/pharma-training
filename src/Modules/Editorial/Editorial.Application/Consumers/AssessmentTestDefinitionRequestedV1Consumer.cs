using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReleaseCourseVersionContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>
/// Assessment asked for a published version's test definition again, its claim check having expired before it copied
/// the document (#547, docs/adr/0054): dispatches <see cref="ReleaseCourseVersionContent"/> for that version, every time
/// it is asked. A second request makes a second release, which Assessment drops by key once it holds the version.
/// </summary>
public sealed class AssessmentTestDefinitionRequestedV1Consumer(IDispatcher dispatcher)
{
    private readonly IDispatcher dispatcher = dispatcher;

    public async Task HandleAsync(
        AssessmentTestDefinitionRequestedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseVersionId).IsNotEmpty();

        var released = await dispatcher.SendAsync(
            new ReleaseCourseVersionContent(message.ToCourseVersionIdentifier()),
            cancellationToken);

        // The release answers success for any version, published or not; a failure is a bug, retried and dead-lettered,
        // and so is a release that answered nothing, on which the switch itself throws.
        _ = released switch
        {
            Unit done => done,
            ApiError error => throw new InvalidOperationException(
                $"Releasing course version {message.CourseVersionId:D} failed: {error.Code}."),
        };
    }
}

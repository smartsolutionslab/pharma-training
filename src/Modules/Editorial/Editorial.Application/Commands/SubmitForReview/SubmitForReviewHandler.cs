using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SubmitForReview;

public sealed partial class SubmitForReviewHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    ILogger<SubmitForReviewHandler> logger)
    : ICommandHandler<SubmitForReview, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        SubmitForReview command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var changed = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => Submit(version, command),
            cancellationToken);
        return changed switch
        {
            ApiError refused => refused,
            CourseIdentifier course => Logged(course, command.Version),
        };
    }

    private static Result<CourseIdentifier> Submit(
        CourseVersion version,
        SubmitForReview command)
    {
        var submitted = version.SubmitForReview(command.Editor);
        if (submitted.WithApiErrors() is ApiError refused) return refused;

        return version.Course;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {CourseVersion} of course {Course} is submitted for review.")]
    private static partial void LogSubmitted(
        ILogger logger,
        Guid courseVersion,
        Guid course);

    private Unit Logged(
        CourseIdentifier course,
        CourseVersionIdentifier version)
    {
        LogSubmitted(logger, version.Value, course.Value);

        return Unit.Value;
    }
}

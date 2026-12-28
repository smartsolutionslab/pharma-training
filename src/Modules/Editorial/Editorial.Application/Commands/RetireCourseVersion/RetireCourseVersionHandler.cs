using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.IntegrationEvents;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RetireCourseVersion;

/// <summary>
/// Retires the version and announces it with <see cref="CourseVersionRetiredV1"/> through the unit of work, so the
/// event is sent only with a commit that succeeds (ADR 0002: a lost race sends nothing). In the same save it requests the
/// course's content index (<see cref="CourseContentIndexRequestedV1"/>, #616), since the retired content leaves it.
/// </summary>
public sealed partial class RetireCourseVersionHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<RetireCourseVersionHandler> logger)
    : ICommandHandler<RetireCourseVersion, Result<Unit>>
{
    public async Task<Result<Unit>> HandleAsync(
        RetireCourseVersion command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var changed = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => RetireAsync(version, command),
            cancellationToken);
        return changed switch
        {
            ApiError refused => refused,
            CourseIdentifier course => Logged(course, command.Version),
        };
    }

    private async Task<Result<CourseIdentifier>> RetireAsync(
        CourseVersion version,
        RetireCourseVersion command)
    {
        var retired = version.Retire(command.Editor, Timestamp.From(time.GetUtcNow()));
        if (retired.WithApiErrors() is ApiError refused) return refused;

        await unitOfWork.PublishAsync(version.ToCourseVersionRetiredV1());
        await unitOfWork.PublishAsync(new CourseContentIndexRequestedV1(version.Course.Value));

        return version.Course;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {CourseVersion} of course {Course} is retired.")]
    private static partial void LogRetired(
        ILogger logger,
        Guid courseVersion,
        Guid course);

    private Unit Logged(
        CourseIdentifier course,
        CourseVersionIdentifier version)
    {
        LogRetired(logger, version.Value, course.Value);

        return Unit.Value;
    }
}

using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReturnToDraft;

/// <summary>
/// Returns a version to draft and stores the record of the return under the editor's id and display name; an editor
/// Editorial has erased (#115) is recorded under their id alone, with the reason.
/// </summary>
public sealed partial class ReturnToDraftHandler(
    ICourseVersionStore versions,
    IErasedPersonStore erased,
    IEditorialUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<ReturnToDraftHandler> logger)
    : ICommandHandler<ReturnToDraft, Result<Unit>>
{
    private readonly IErasedPersonStore erased = erased;

    public async Task<Result<Unit>> HandleAsync(
        ReturnToDraft command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var changed = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => ReturnAsync(version, command, cancellationToken),
            cancellationToken);
        return changed switch
        {
            ApiError refused => refused,
            CourseIdentifier course => Logged(course, command.Version),
        };
    }

    private async Task<Result<CourseIdentifier>> ReturnAsync(
        CourseVersion version,
        ReturnToDraft command,
        CancellationToken cancellationToken)
    {
        // Held until the commit, as the erasure holds them, so the name is either forgotten after this return or not
        // stored at all: an erased editor's account and token can outlive their erasure (#115). Held after the load,
        // which reads in a snapshot transaction of its own; the hold begins the transaction the commit ends.
        await erased.HoldAsync(command.Editor, cancellationToken);
        var name = await erased.IsErasedAsync(command.Editor, cancellationToken) ? null : command.EditorName;

        var returned = version.ReturnToDraft(
            command.Editor,
            name,
            command.Reason,
            Timestamp.From(time.GetUtcNow()));
        return returned switch
        {
            CourseVersionWorkflowError refusal => CourseVersionFailures.From(refusal),
            CourseVersionReturn record => Recorded(version, record),
        };
    }

    private CourseIdentifier Recorded(
        CourseVersion version,
        CourseVersionReturn record)
    {
        // The record is saved in the version's own transaction, under its row version: a reaction would run after the
        // commit and is never retried, so the audit trail could lose a return (ADR 0013).
        versions.AddReturn(record);

        return version.Course;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Version {CourseVersion} of course {Course} is returned to draft.")]
    private static partial void LogReturned(
        ILogger logger,
        Guid courseVersion,
        Guid course);

    private Unit Logged(
        CourseIdentifier course,
        CourseVersionIdentifier version)
    {
        LogReturned(logger, version.Value, course.Value);

        return Unit.Value;
    }
}

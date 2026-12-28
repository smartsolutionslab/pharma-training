using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>Everything the examination's use cases refuse, each with its own code.</summary>
public static class ExaminationFailures
{
    /// <summary>No examination of the caller's by this id or session; another person's is answered alike.</summary>
    public static ApiError NotFound(ExaminationIdentifier id) => new ExaminationNotFound(id);

    public static ApiError IdentityIncomplete() => new IdentityIncomplete();

    /// <summary>A write that lost the append race on the examination's stream; nothing of it was stored or announced.</summary>
    public static ApiError Changed(ExaminationIdentifier id) => new ExaminationChanged(id);

    /// <summary>Another save came at the same moment and PostgreSQL ended this one; try again.</summary>
    public static ApiError ConcurrentSave() => new AssessmentConcurrentSave();

    /// <summary>How a save of the stream lost a race: a stream that moved on is the changed code, a deadlock a concurrent save.</summary>
    public static ApiError LostRace(
        LostRace race,
        ExaminationIdentifier id) => race switch
        {
            VersionMovedOn => Changed(id),
            SaveDeadlocked => ConcurrentSave(),
        };

    public static ApiError TestDefinitionMissing(CourseVersionIdentifier courseVersionId) =>
        new TestDefinitionMissing(courseVersionId);

    /// <summary>
    /// The examination's own refusals: a step its state does not allow conflicts with it, a question outside the open
    /// attempt is not found, and an answer with an option the question does not offer, or a second one to a single choice
    /// question, is unprocessable. A completion before the exhaustion is a consumer's, which logs it; it conflicts. The handlers load the definition by the examination's own version, so a definition
    /// of another version is a bug: a 500 without details. The union is closed and the switch has no discard arm, so a
    /// new case fails the build until it is mapped here.
    /// </summary>
    public static ApiError From(ExaminationError error) => error switch
    {
        ExaminationNotUnlocked refusal => ApiError.From(refusal, HttpStatusCode.Conflict),
        NoOpenAttempt refusal => ApiError.From(refusal, HttpStatusCode.Conflict),
        QuestionNotInAttempt refusal => ApiError.From(refusal, HttpStatusCode.NotFound),
        OptionNotInQuestion refusal => ApiError.From(refusal, HttpStatusCode.UnprocessableEntity),
        SingleChoiceTakesOneOption refusal => ApiError.From(refusal, HttpStatusCode.UnprocessableEntity),
        CompletionPredatesExhaustion refusal => ApiError.From(refusal, HttpStatusCode.Conflict),
        DefinitionOfAnotherVersion refusal => throw new InvalidOperationException(
            $"The examination {refusal.Examination} was scored against the definition of course version {refusal.CourseVersion}, not its own."),
    };
}

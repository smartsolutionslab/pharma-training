namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>Everything the Examination aggregate refuses, each with its own code; the Application maps them to an ApiError.</summary>
public static class ExaminationErrors
{
    public static ExaminationError NotUnlocked(
        ExaminationIdentifier examination,
        ExaminationStatus status) => new ExaminationNotUnlocked(examination, status);

    public static ExaminationError NoOpenAttempt(ExaminationIdentifier examination) => new NoOpenAttempt(examination);

    public static ExaminationError QuestionNotInAttempt(
        ExaminationIdentifier examination,
        QuestionVersionIdentifier question) => new QuestionNotInAttempt(examination, question);

    public static ExaminationError OptionNotInQuestion(
        ExaminationIdentifier examination,
        QuestionVersionIdentifier question,
        AnswerOptionIdentifier option) => new OptionNotInQuestion(examination, question, option);

    public static ExaminationError SingleChoiceTakesOneOption(
        ExaminationIdentifier examination,
        QuestionVersionIdentifier question) => new SingleChoiceTakesOneOption(examination, question);

    public static ExaminationError CompletionPredatesExhaustion(
        ExaminationIdentifier examination,
        Timestamp completedAt,
        Timestamp exhaustedAt) => new CompletionPredatesExhaustion(examination, completedAt, exhaustedAt);

    public static ExaminationError DefinitionOfAnotherVersion(
        ExaminationIdentifier examination,
        CourseVersionIdentifier courseVersion) => new DefinitionOfAnotherVersion(examination, courseVersion);
}

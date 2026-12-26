using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

/// <summary>
/// A test definition's questions as an answer may choose from them (#696): each question's options, single choice where
/// it has one correct option, as the tests' definitions are written.
/// </summary>
internal static class Answerables
{
    public static IReadOnlyCollection<AnswerableQuestion> Of(TestDefinition definition) =>
        [.. definition.Questions.Select(question => new AnswerableQuestion(
            question.Question,
            question.CorrectOptions.Count == 1 ? QuestionChoice.SingleChoice : QuestionChoice.MultipleChoice,
            question.Options))];
}

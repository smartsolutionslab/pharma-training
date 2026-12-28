using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;

/// <summary>
/// What Assessment reads from <see cref="TestDefinitionPublishedV2"/> and its <see cref="TestDefinitionContentV1"/>
/// document, as its own values: the copy it scores against, questions and options at their 1-based positions in
/// Editorial's order. A value its factory refuses is thrown by the factory; the consumer refuses the rest before.
/// </summary>
internal static class TestDefinitionPublishedV2Mappings
{
    extension(TestDefinitionPublishedV2 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        public TestDefinitionCopy ToTestDefinitionCopy(TestDefinitionContentV1 document)
        {
            var version = message.ToCourseVersionIdentifier();
            List<TestQuestionCopy> questions =
                [.. document.Questions.Select((question, index) => ToQuestionCopy(version, question, index + 1))];
            return new TestDefinitionCopy
            {
                CourseVersionId = version,
                CourseId = CourseIdentifier.From(message.CourseId),
                PassingScorePercent = ScorePercent.From(message.PassingScorePercent),
                MaxAttempts = AttemptNumber.From(message.MaxAttempts),
                Questions = questions,
            };
        }
    }

    private static TestQuestionCopy ToQuestionCopy(
        CourseVersionIdentifier version,
        TestQuestionV1 question,
        int position)
    {
        var id = QuestionVersionIdentifier.From(question.QuestionId);
        List<TestOptionCopy> options =
            [.. question.Options.Select((option, index) => ToOptionCopy(version, id, option, index + 1))];
        return new TestQuestionCopy
        {
            CourseVersionId = version,
            QuestionId = id,
            Position = CopyPosition.From(position),
            ChapterId = ChapterIdentifier.From(question.ChapterId),
            Type = ToTestQuestionType(question.Type),
            Text = QuestionText.From(question.Text),
            Options = options,
        };
    }

    private static TestOptionCopy ToOptionCopy(
        CourseVersionIdentifier version,
        QuestionVersionIdentifier question,
        AnswerOptionV1 option,
        int position) =>
        new()
        {
            CourseVersionId = version,
            QuestionId = question,
            OptionId = AnswerOptionIdentifier.From(option.AnswerOptionId),
            Position = CopyPosition.From(position),
            Text = OptionText.From(option.Text),
            IsCorrect = Correctness.From(option.IsCorrect),
        };

    private static TestQuestionType ToTestQuestionType(QuestionTypeV1 type) => type switch
    {
        QuestionTypeV1.SingleChoice => TestQuestionType.SingleChoice,
        QuestionTypeV1.MultipleChoice => TestQuestionType.MultipleChoice,
        _ => throw new InvalidOperationException($"Question type {type} has no counterpart in Assessment; the consumer lets only defined values through."),
    };
}

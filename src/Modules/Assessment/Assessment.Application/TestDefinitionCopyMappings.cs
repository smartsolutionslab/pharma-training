using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;

/// <summary>A copy of a version's test becomes the definition the aggregate scores against, its questions and options in position order. For scoring only.</summary>
public static class TestDefinitionCopyMappings
{
    extension(TestDefinitionCopy copy)
    {
        public TestDefinition ToDefinition()
        {
            Ensure.That(copy).IsNotNull();

            return new TestDefinition(
                copy.CourseVersionId,
                [.. copy.Questions.OrderBy(question => question.Position.Value).Select(ToDefinedQuestion)],
                copy.PassingScorePercent,
                copy.MaxAttempts);
        }
    }

    private static DefinedQuestion ToDefinedQuestion(TestQuestionCopy question)
    {
        List<TestOptionCopy> options = [.. question.Options.OrderBy(option => option.Position.Value)];
        return new DefinedQuestion(
            question.QuestionId,
            question.ChapterId,
            [.. options.Select(option => option.OptionId)],
            [.. options.Where(option => option.IsCorrect.Value).Select(option => option.OptionId)]);
    }
}

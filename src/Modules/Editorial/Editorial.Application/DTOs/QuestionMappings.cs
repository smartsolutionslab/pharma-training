using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>A question as the module's endpoints answer it, at the place in its version it is given.</summary>
public static class QuestionMappings
{
    /// <summary>For an EF Core <c>Select</c>, at its stored position and with its options in theirs, which Infrastructure reads.</summary>
    public static Expression<Func<Question, EditorialQuestionDto>> ToDtoExpression(
        Expression<Func<Question, int>> position,
        Expression<Func<AnswerOption, int>> optionPosition)
    {
        var toOptionDto = AnswerOptionMappings.ToDtoExpression();
        return question => new EditorialQuestionDto(
            question.Id.Value,
            position.Compile()(question),
            question.Chapter.Value,
            question.Text.Value,
            question.Type.ToDto(),
            question.Options.OrderBy(optionPosition.Compile()).Select(toOptionDto.Compile()).ToList(),
            question.Provenance.ToDto(),
            question.Origin.ToDto(),
            question.Review.ToDto(),
            question.ReviewedBy == null ? null : question.ReviewedBy.Value,
            question.ReviewedAt == null ? null : question.ReviewedAt.Value,
            question.ReviewedByName == null ? null : question.ReviewedByName.Value,
            question.ReviewedAt == null ? null : question.ReviewedAt.Value);
    }

    extension(Question question)
    {
        public EditorialQuestionDto ToDto(int position)
        {
            Ensure.That(question).IsNotNull();

            List<EditorialAnswerOptionDto> options = [.. question.Options.Select(option => option.ToDto())];
            return new EditorialQuestionDto(
                question.Id.Value,
                position,
                question.Chapter.Value,
                question.Text.Value,
                question.Type.ToDto(),
                options,
                question.Provenance.ToDto(),
                question.Origin.ToDto(),
                question.Review.ToDto(),
                question.ReviewedBy?.Value,
                question.ReviewedAt?.Value,
                question.ReviewedByName?.Value,
                question.ReviewedAt?.Value);
        }
    }
}

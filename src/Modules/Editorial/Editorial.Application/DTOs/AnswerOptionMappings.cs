using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>An answer option as the module's endpoints answer it.</summary>
public static class AnswerOptionMappings
{
    public static Expression<Func<AnswerOption, EditorialAnswerOptionDto>> ToDtoExpression() =>
        option => new EditorialAnswerOptionDto(
            option.Id.Value,
            option.Text.Value,
            option.Correctness == Correctness.Correct);

    extension(AnswerOption option)
    {
        public EditorialAnswerOptionDto ToDto()
        {
            Ensure.That(option).IsNotNull();

            return new EditorialAnswerOptionDto(
                option.Id.Value,
                option.Text.Value,
                option.Correctness == Correctness.Correct);
        }
    }
}

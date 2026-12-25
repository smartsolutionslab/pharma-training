using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// The values the body names, made by their factories; one the body lacks is refused like one out of range. What a
/// refused one answers is the endpoint's to say.
/// </summary>
internal static class EditorialBlueprintRequestMappings
{
    extension(EditorialBlueprintRequest request)
    {
        public bool TryToQuestionCount([NotNullWhen(true)] out QuestionCount? count)
        {
            count = null;
            return request.Questions is { } value && QuestionCount.TryFrom(value, out count);
        }

        public bool TryToScorePercent([NotNullWhen(true)] out ScorePercent? score)
        {
            score = null;
            return request.PassingScorePercent is { } value && ScorePercent.TryFrom(value, out score);
        }

        public bool TryToRecurrenceInterval([NotNullWhen(true)] out RecurrenceInterval? validity)
        {
            validity = null;
            return request.ValidityMonths is { } value && RecurrenceInterval.TryFrom(value, out validity);
        }
    }
}

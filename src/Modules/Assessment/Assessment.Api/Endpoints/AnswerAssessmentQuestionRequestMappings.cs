using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.AnswerQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api.Endpoints;

/// <summary>
/// The learner's answer as the command that records it. An empty answer is refused rather than taken as clearing it,
/// since an unanswered question already counts as wrong, and so is an option chosen twice or the empty Guid: each
/// throws through its guard, which the host answers with 400 <c>invalid-argument</c>.
/// </summary>
public static class AnswerAssessmentQuestionRequestMappings
{
    extension(AnswerAssessmentQuestionRequest request)
    {
        public AnswerQuestion ToAnswerQuestion(
            ExaminationIdentifier examination,
            QuestionVersionIdentifier question,
            AssessmentCaller caller)
        {
            Ensure.That(request).IsNotNull();
            Ensure.That(request.OptionIds, "optionIds").IsNotNull();
            Ensure.That(request.OptionIds.Count, "optionIds").AtLeast(1);
            Ensure.That(request.OptionIds.Distinct().Count(), "optionIds").Satisfies(
                distinct => distinct == request.OptionIds.Count,
                "each option is chosen once.");

            List<AnswerOptionIdentifier> chosen = [.. request.OptionIds.Select(AnswerOptionIdentifier.From)];
            return new AnswerQuestion(examination, caller.ToPersonIdentifier(), question, chosen);
        }
    }
}

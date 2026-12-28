using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Api.Endpoints;

/// <summary>
/// The ids a route or a body names, as Assessment's own. None of them may be the empty Guid, which the factory throws on; an
/// endpoint that answers it differently refuses it before.
/// </summary>
internal static class AssessmentIdMappings
{
    extension(Guid id)
    {
        public AnswerOptionIdentifier ToAnswerOptionIdentifier() => AnswerOptionIdentifier.From(id);

        public ExaminationIdentifier ToExaminationIdentifier() => ExaminationIdentifier.From(id);

        public QuestionVersionIdentifier ToQuestionVersionIdentifier() => QuestionVersionIdentifier.From(id);
    }
}

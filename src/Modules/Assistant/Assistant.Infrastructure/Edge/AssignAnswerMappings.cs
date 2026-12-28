using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class AssignAnswerMappings
{
    extension(AssignAnswer answer)
    {
        public CourseAssignmentOutcome ToCourseAssignmentOutcome() => new(
            [.. answer.Assigned.Select(assigned => PersonIdentifier.From(assigned.PersonId))],
            [.. answer.Refused.Select(refused => refused.ToRefusedPerson())]);
    }

    extension(RefusedAnswer refused)
    {
        public RefusedPerson ToRefusedPerson() => new(
            PersonIdentifier.From(refused.PersonId),
            RefusalCode.From(refused.Code));
    }
}

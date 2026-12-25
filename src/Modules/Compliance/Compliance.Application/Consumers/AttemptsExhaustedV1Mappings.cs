using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="AttemptsExhaustedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class AttemptsExhaustedV1Mappings
{
    extension(AttemptsExhaustedV1 message)
    {
        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);
    }
}

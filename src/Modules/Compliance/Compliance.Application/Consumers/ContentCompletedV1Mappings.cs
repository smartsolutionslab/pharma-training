using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="ContentCompletedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class ContentCompletedV1Mappings
{
    extension(ContentCompletedV1 message)
    {
        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);
    }
}

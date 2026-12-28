using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="CourseVersionPublishedV3"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionPublishedV3Mappings
{
    extension(CourseVersionPublishedV3 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        public CourseIdentifier ToCourseIdentifier() => CourseIdentifier.From(message.CourseId);

        public VersionNumber ToVersionNumber() => VersionNumber.From(message.VersionNumber);

        public CourseTitle ToCourseTitle() => CourseTitle.From(message.Title);

        public ValidityMonths ToValidityMonths() => ValidityMonths.From(message.ValidityMonths);

        public CourseDescription? ToCourseDescription() =>
            message.Description is null ? null : CourseDescription.From(message.Description);
    }
}

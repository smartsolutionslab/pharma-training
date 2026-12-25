using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>What Certification reads from <see cref="CourseVersionPublishedV3"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionPublishedV3Mappings
{
    extension(CourseVersionPublishedV3 message)
    {
        public CourseVersionId ToCourseVersionId() => CourseVersionId.From(message.CourseVersionId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);

        public CourseVersionNumber ToCourseVersionNumber() => CourseVersionNumber.From(message.VersionNumber);

        public CourseTitle ToCourseTitle() => CourseTitle.From(message.Title);

        public RecurrenceInterval ToRecurrenceInterval() => RecurrenceInterval.From(message.ValidityMonths);
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RepublishCourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>What a republish sent, as the module's endpoint answers it.</summary>
public static class RepublishedEventsMappings
{
    extension(RepublishedEvents events)
    {
        public EditorialRepublishedEventsDto ToDto()
        {
            Ensure.That(events).IsNotNull();

            return new EditorialRepublishedEventsDto(
                events.CourseVersions.Value,
                events.TestDefinitions.Value,
                events.FileReleases.Value,
                events.Retirements.Value,
                events.ThumbnailReleases.Value);
        }
    }
}

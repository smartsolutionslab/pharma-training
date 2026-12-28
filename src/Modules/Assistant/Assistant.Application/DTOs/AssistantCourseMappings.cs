using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>A course the catalog listed as the assignment needs it: its identity and its title.</summary>
public static class AssistantCourseMappings
{
    extension(AssistantCourseDto course)
    {
        public CourseIdentifier ToCourseIdentifier()
        {
            Ensure.That(course).IsNotNull();
            return CourseIdentifier.From(course.CourseId);
        }

        public CourseTitle ToCourseTitle()
        {
            Ensure.That(course).IsNotNull();
            return CourseTitle.From(course.Title);
        }
    }
}

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A page of Catalog's courses.</summary>
[HoldsPrimitives("Catalog's JSON for a page of courses; CoursesAnswerMappings reads it.")]
internal sealed record CoursesAnswer(
    IReadOnlyList<CourseAnswer> Items,
    int TotalCount,
    int Page,
    int PageSize) : IAnswer
{
    public bool IsWhole => Items.All(course => course is not null && course.CourseId != Guid.Empty);
}

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>
/// A search of published course content (#616 D8): the passages found, nearest first. It is no list of records: at
/// most <c>8</c> passages, with no total and no next page.
/// </summary>
/// <param name="Passages">The passages found, nearest first; fewer than asked when the module has fewer, or when a version was retired since it was indexed.</param>
public sealed record EditorialCourseContentSearchDto(IReadOnlyList<EditorialCourseContentPassageDto> Passages);

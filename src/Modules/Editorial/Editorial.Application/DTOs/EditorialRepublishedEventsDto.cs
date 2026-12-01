namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>
/// What a republish of Editorial's course-version events sent: the course versions, their test definitions, the file
/// releases of those with PDF or video chapters, the retirements, and the thumbnail releases of those with a thumbnail
/// (#503), each counted once per event. <c>CourseVersions</c> counts each version once, though it goes out as V1 and V2.
/// </summary>
public sealed record EditorialRepublishedEventsDto(int CourseVersions, int TestDefinitions, int FileReleases, int Retirements, int ThumbnailReleases);

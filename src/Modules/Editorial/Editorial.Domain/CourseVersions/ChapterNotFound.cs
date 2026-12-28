namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

public sealed record ChapterNotFound(
    CourseVersionIdentifier Version,
    ChapterIdentifier Chapter)
    : DomainError("editorial.chapter-not-found", "The course version has no such chapter.");

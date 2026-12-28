namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

public sealed record OrderDoesNotMatchChapters(CourseVersionIdentifier Version)
    : DomainError("editorial.order-does-not-match", "The order must name every chapter exactly once.");

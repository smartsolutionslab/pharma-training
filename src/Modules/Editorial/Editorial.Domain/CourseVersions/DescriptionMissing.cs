namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

/// <summary>A version without a description is neither submitted nor published (#503, docs/adr/0051).</summary>
public sealed record DescriptionMissing(CourseVersionIdentifier Version)
    : DomainError("editorial.description-missing", "A course needs a description before it is submitted or published.");

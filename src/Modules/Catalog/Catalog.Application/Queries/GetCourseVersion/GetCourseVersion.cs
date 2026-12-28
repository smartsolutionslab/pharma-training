using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Queries.GetCourseVersion;

/// <summary>One course version by its id, retired or superseded too.</summary>
public sealed record GetCourseVersion(CourseVersionIdentifier Id) : IQuery<Result<CatalogCourseVersionDto>>;

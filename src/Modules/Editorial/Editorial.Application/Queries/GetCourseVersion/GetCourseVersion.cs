using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.GetCourseVersion;

/// <summary>One course version with its chapters in order.</summary>
public sealed record GetCourseVersion(CourseVersionIdentifier Id) : IQuery<Result<EditorialCourseVersionDto>>;

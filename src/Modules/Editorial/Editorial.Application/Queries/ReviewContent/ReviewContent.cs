using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.ReviewContent;

/// <summary>An AI review of one course version's chapters with text, with hints per chapter; it changes nothing.</summary>
public sealed record ReviewContent(CourseVersionIdentifier Id) : IQuery<Result<EditorialContentReviewDto>>;

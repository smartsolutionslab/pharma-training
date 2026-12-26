using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// A version as the store reads it for a query, its thumbnail's URL still missing, and the blob the handler signs that
/// URL on: a DTO never names the blob.
/// </summary>
public sealed record CourseVersionWithThumbnail(
    EditorialCourseVersionDto Version,
    BlobReference? Thumbnail);

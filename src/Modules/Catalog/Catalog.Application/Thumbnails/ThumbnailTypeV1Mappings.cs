using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Thumbnails;

/// <summary>Editorial's thumbnail type as Catalog's; the consumer refused an undefined one first.</summary>
public static class ThumbnailTypeV1Mappings
{
    extension(ThumbnailTypeV1 type)
    {
        public ThumbnailType ToThumbnailType() => type switch
        {
            ThumbnailTypeV1.Png => ThumbnailType.Png,
            ThumbnailTypeV1.Jpeg => ThumbnailType.Jpeg,
            ThumbnailTypeV1.Webp => ThumbnailType.Webp,
            _ => throw new UnreachableException($"Thumbnail type {(int)type} is not defined."),
        };
    }
}

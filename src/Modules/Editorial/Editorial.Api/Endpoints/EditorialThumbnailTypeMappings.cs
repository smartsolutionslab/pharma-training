using System.Diagnostics;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>A thumbnail upload's type as the type its use case names; an undefined one is refused before it is mapped, so meeting one here is a bug.</summary>
internal static class EditorialThumbnailTypeMappings
{
    extension(EditorialThumbnailType type)
    {
        public ThumbnailType ToThumbnailType() => type switch
        {
            EditorialThumbnailType.Png => ThumbnailType.Png,
            EditorialThumbnailType.Jpeg => ThumbnailType.Jpeg,
            EditorialThumbnailType.Webp => ThumbnailType.Webp,
            _ => throw new UnreachableException($"Undefined thumbnail type {type}."),
        };
    }
}

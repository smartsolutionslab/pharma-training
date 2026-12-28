using SmartSolutionsLab.PharmaTraining.Contracts.Catalog;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>What Editorial reads from <see cref="CatalogCourseVersionContentRequestedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CatalogCourseVersionContentRequestedV1Mappings
{
    extension(CatalogCourseVersionContentRequestedV1 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Catalog;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>What Catalog reads from <see cref="CourseVersionPublishedV3"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CourseVersionPublishedV3Mappings
{
    extension(CourseVersionPublishedV3 message)
    {
        public CourseVersionIdentifier ToCourseVersionIdentifier() => CourseVersionIdentifier.From(message.CourseVersionId);

        public CourseIdentifier ToCourseIdentifier() => CourseIdentifier.From(message.CourseId);

        public VersionNumber ToVersionNumber() => VersionNumber.From(message.VersionNumber);

        public CourseTitle ToCourseTitle() => CourseTitle.From(message.Title);

        public ValidityMonths ToValidityMonths() => ValidityMonths.From(message.ValidityMonths);

        public CourseDescription? ToCourseDescription() =>
            message.Description is null ? null : CourseDescription.From(message.Description);

        /// <summary>What Catalog asks Editorial for when the claim check expired: a new release of the version's content.</summary>
        public CatalogCourseVersionContentRequestedV1 ToCatalogCourseVersionContentRequestedV1() => new(message.CourseVersionId);

        /// <summary>Catalog's own copy of the version's content document, named after the version and the document's hash.</summary>
        public BlobName ToContentCopyName() =>
            BlobName.From($"course-versions/{message.CourseVersionId:D}/content-{message.Content.Sha256}.json");
    }
}

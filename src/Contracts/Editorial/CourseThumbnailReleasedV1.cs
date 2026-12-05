namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// Editorial released the thumbnail of a published course version (#503, docs/adr/0051), published in the same unit of
/// work as <see cref="CourseVersionPublishedV2"/> when the version has one, and again, with a URL signed then, by every
/// republish (docs/adr/0019); consumed by Catalog and Compliance, which copy it into their own containers (docs/adr/0002)
/// under a name derived from the version, their deduplication. <see cref="ReadUrl"/> is a bearer credential for
/// Editorial's blob, valid for at most 15 minutes after signing; it is worthless after <see cref="ExpiresAt"/>.
/// </summary>
/// <param name="CourseVersionId">The published course version the thumbnail belongs to.</param>
/// <param name="Type">The image's type: PNG, JPEG or WebP.</param>
/// <param name="ReadUrl">A read URL on Editorial's blob, signed with the type's content type and an attachment disposition; a bearer credential until <paramref name="ExpiresAt"/>.</param>
/// <param name="ExpiresAt">When the storage service starts refusing <paramref name="ReadUrl"/>, at most 15 minutes after signing.</param>
public sealed record CourseThumbnailReleasedV1(
    Guid CourseVersionId,
    ThumbnailTypeV1 Type,
    Uri ReadUrl,
    DateTimeOffset ExpiresAt) : IntegrationEvent;

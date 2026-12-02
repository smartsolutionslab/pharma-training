using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Thumbnails;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>
/// Copies the thumbnail Editorial released into Compliance's own container, under the name
/// <see cref="CourseThumbnails.NameFor"/> derives, and records it once the copy is there (docs/adr/0051, docs/adr/0002).
/// A recorded row is the deduplication: a second delivery or a republish copies nothing and leaves the URL untouched.
/// A copy that fails, an expired source first, throws, so the message is retried and then dead-lettered; a lost race
/// on the row's key is retried and then finds the row. It does not wait for the version: the release may arrive first.
/// The copy may take up to its network timeout (10 minutes) and can start while the URL is valid (15 minutes), so the
/// message has 30 minutes instead of the default 60 seconds.
/// </summary>
public sealed class CourseThumbnailReleasedV1Consumer(
    ICourseVersionStore versions,
    IComplianceUnitOfWork unitOfWork,
    IBlobCopies copies)
{
    [ConsumerTimeout(30)]
    public async Task HandleAsync(
        CourseThumbnailReleasedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, before anything is copied; the URL is a bearer credential and never in a message.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseVersionId, nameof(message.CourseVersionId)).IsNotEmpty();
        Ensure.That((int)message.Type, nameof(message.Type)).Satisfies(
            _ => Enum.IsDefined(message.Type),
            "must be Png, Jpeg or Webp.");
        Ensure.That(message.ReadUrl, nameof(message.ReadUrl)).IsNotNull();

        var version = CourseVersionId.From(message.CourseVersionId);
        if (await versions.HasThumbnailAsync(version, cancellationToken)) return;

        var type = CourseThumbnails.From(message.Type);
        await copies.CopyFromAsync(
            new BlobUrl(message.ReadUrl, message.ExpiresAt),
            CourseThumbnails.NameFor(version, type),
            cancellationToken);
        versions.Add(CourseVersionThumbnail.Of(version, type));
        await unitOfWork.CommitAsync(cancellationToken);
    }
}

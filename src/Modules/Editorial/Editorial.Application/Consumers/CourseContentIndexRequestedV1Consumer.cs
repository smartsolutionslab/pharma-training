using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Llm;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ContentIndexing;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Consumers;

/// <summary>
/// Makes a course's passages in the index match what is published (#616, D6): the published version's passages, its
/// text chapters' alone (#677), or none when the course has no published version. A republish sends one request per
/// course with an announced version, retired ones included, so it removes a PDF passage indexed before #677. It reads
/// the published version again after the write and throws when it changed meanwhile, so the retry indexes what is
/// published then. Without an embeddings model it logs a warning naming the course and returns, since retrying cannot
/// help; any other failure propagates, to be retried and dead-lettered. Idempotent by state, not by the event's
/// identifier: a second delivery writes the same passages again.
/// </summary>
public sealed partial class CourseContentIndexRequestedV1Consumer(
    ICourseVersionStore versions,
    ICourseContentIndex index,
    ILogger<CourseContentIndexRequestedV1Consumer> logger)
{
    private readonly ICourseVersionStore versions = versions;
    private readonly ICourseContentIndex index = index;
    private readonly ILogger<CourseContentIndexRequestedV1Consumer> logger = logger;

    // Embedding every passage of a long course may take several calls to the provider, each retried on a 429, so the
    // message gets 30 minutes instead of Wolverine's 60 seconds, as Catalog's content consumer has.
    [ConsumerTimeout(30)]
    public async Task HandleAsync(
        CourseContentIndexRequestedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId).IsNotEmpty();

        var course = CourseId.From(message.CourseId);
        var published = await versions.FindPublishedOfCourseAsync(course, cancellationToken);
        var passages = published.HasValue ? CourseContentPassages.Of(published.Value) : [];
        try
        {
            await index.ReplaceCourseAsync(course, passages, cancellationToken);
        }
        catch (ModelNotConfiguredException)
        {
            NotIndexed(logger, message.CourseId);
            return;
        }

        var now = await versions.FindPublishedOfCourseAsync(course, cancellationToken);
        if (IdOf(now) != IdOf(published))
        {
            throw new InvalidOperationException(
                $"The published version of course {message.CourseId:D} changed while it was indexed; indexing it again.");
        }
    }

    private static CourseVersionId? IdOf(Option<CourseVersion> version) =>
        version.HasValue ? version.Value.Id : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Course {Course} was not indexed: no embeddings model is configured; republish to index it.")]
    private static partial void NotIndexed(
        ILogger logger,
        Guid course);
}

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The object mother of the integration events the tests send as their publishers would: what most of them build alike.
/// </summary>
internal static class SentEvents
{
    /// <summary>Metadata of an event that happens now.</summary>
    public static EventMetadata NewMetadata() => new(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow());

    /// <summary>A published version's one text chapter, "Grundlagen", in the first place.</summary>
    public static SentChapter TextChapter() =>
        new(Guid.CreateVersion7(), 1, "Grundlagen", "Text", null, "# Grundlagen", null);

    /// <summary>A membership that starts now, under an id of its own.</summary>
    public static StartedEvent Started(
        Guid personId,
        Guid pharmacyId,
        string displayName,
        string jobFunction,
        string role) =>
        new(
            Guid.CreateVersion7(),
            personId,
            pharmacyId,
            displayName,
            jobFunction,
            role,
            TimeProvider.System.GetUtcNow(),
            NewMetadata());

    /// <summary>The first version of the course, published now with <see cref="TextChapter"/>, valid for 24 months.</summary>
    public static PublishedEvent Published(Guid courseId)
    {
        IReadOnlyList<SentChapter> chapters = [TextChapter()];
        return new(courseId, Guid.CreateVersion7(), 1, $"Hygiene {Guid.CreateVersion7()}", 24, chapters, NewMetadata());
    }
}

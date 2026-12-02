namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// A stock video or image of the media manifest (<c>demo-media.json</c>, docs/adr/0056): where it is downloaded from and
/// its page, author and licence, who checked them and when, and its bytes pinned by length and sha256. A video has a
/// duration of 1 to 30 seconds and is at most 1920 × 1080 either way round (#505); an image has no duration.
/// </summary>
public sealed record DemoMedia(
    string Id,
    DemoMediaKind Kind,
    string? ContentType,
    string? Title,
    string? SourcePage,
    string? Download,
    string? Author,
    string? AuthorPage,
    string? License,
    string? LicenseUrl,
    DateOnly? CheckedOn,
    string? CheckedBy,
    string? Sha256,
    long Bytes,
    int? DurationSeconds,
    int? Width,
    int? Height);

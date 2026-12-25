using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// The course versions and their retirements in memory, and the module's unit of work over them: what is added is
/// stored only once committed. The current versions are listed as the store in Infrastructure lists them: the highest
/// version of each course, while it is not retired, by title. #509: the thumbnails Catalog copied, one per version, and
/// how often they were looked up for a page, so a test sees a page read them in one query.
/// </summary>
internal sealed class InMemoryCourseVersionStore : ICourseVersionStore, ICatalogUnitOfWork
{
    private readonly List<CourseVersion> addedVersions = [];
    private readonly List<CourseVersionRetirement> addedRetirements = [];
    private readonly List<CourseVersionThumbnail> addedThumbnails = [];

    public List<CourseVersion> Stored { get; } = [];

    public List<CourseVersionRetirement> Retirements { get; } = [];

    public List<CourseVersionThumbnail> Thumbnails { get; } = [];

    public int Commits { get; private set; }

    /// <summary>#547: every integration event published through the unit of work, in order.</summary>
    public List<IntegrationEvent> Published { get; } = [];

    /// <summary>How many times <see cref="FindThumbnailsAsync"/> was asked.</summary>
    public int ThumbnailQueries { get; private set; }

    public Task<bool> ExistsAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.Any(version => version.Id == courseVersionId));

    public void Add(CourseVersion version) => addedVersions.Add(version);

    public Task<bool> IsRetiredAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Retirements.Any(retirement => retirement.Id == courseVersionId));

    public void Add(CourseVersionRetirement retirement) => addedRetirements.Add(retirement);

    public Task<Option<CourseVersion>> FindAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.SingleOrDefault(version => version.Id == courseVersionId) is { } version ? Option<CourseVersion>.Some(version) : Option<CourseVersion>.None);

    public Task<bool> HasNewerVersionAsync(
        CourseIdentifier courseId,
        VersionNumber versionNumber,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.Any(version => version.CourseId == courseId && version.VersionNumber > versionNumber));

    public Task<PagedResult<CourseVersion>> ListCurrentAsync(
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        List<CourseVersion> current = [.. Stored
            .Where(version => !Retirements.Any(retirement => retirement.Id == version.Id))
            .Where(version => !Stored.Any(other => other.CourseId == version.CourseId && other.VersionNumber > version.VersionNumber))
            .OrderBy(version => version.Title.Value, StringComparer.Ordinal)
            .ThenBy(version => version.CourseId.Value)];
        List<CourseVersion> items = [.. current.Skip(page.Skip(pageSize)).Take(pageSize.Value)];
        return Task.FromResult(new PagedResult<CourseVersion>(items, current.Count, page.Value, pageSize.Value));
    }

    public Task<bool> HasThumbnailAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Thumbnails.Any(thumbnail => thumbnail.Id == courseVersionId));

    public void Add(CourseVersionThumbnail thumbnail) => addedThumbnails.Add(thumbnail);

    public Task<Option<CourseVersionThumbnail>> FindThumbnailAsync(
        CourseVersionIdentifier courseVersionId,
        CancellationToken cancellationToken) =>
        Task.FromResult(Thumbnails.SingleOrDefault(thumbnail => thumbnail.Id == courseVersionId) is { } thumbnail
            ? Option<CourseVersionThumbnail>.Some(thumbnail)
            : Option<CourseVersionThumbnail>.None);

    public Task<IReadOnlyList<CourseVersionThumbnail>> FindThumbnailsAsync(
        IReadOnlyCollection<CourseVersionIdentifier> courseVersionIds,
        CancellationToken cancellationToken)
    {
        ThumbnailQueries++;
        IReadOnlyList<CourseVersionThumbnail> found = [.. Thumbnails.Where(thumbnail => courseVersionIds.Contains(thumbnail.Id))];
        return Task.FromResult(found);
    }

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        Published.Add(integrationEvent);
        return Task.CompletedTask;
    }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Stored.AddRange(addedVersions);
        addedVersions.Clear();
        Retirements.AddRange(addedRetirements);
        addedRetirements.Clear();
        Thumbnails.AddRange(addedThumbnails);
        addedThumbnails.Clear();
        Commits++;
        return Task.CompletedTask;
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// The course versions table in memory, and the module's unit of work over it: what is added is stored once committed.
/// A version found for an update is the stored one itself, so a change counts only if the handler commits it. The
/// integration events published through it are kept in <see cref="Published"/> once committed, and so are the records of
/// the returns added through it in <see cref="Returns"/>.
/// </summary>
internal sealed class InMemoryCourseVersionStore : ICourseVersionStore, IEditorialUnitOfWork, IErasedPersonStore
{
    private readonly List<ErasedPerson> addedErasedPersons = [];
    private readonly List<CourseVersion> added = [];
    private readonly List<IntegrationEvent> pending = [];
    private readonly List<CourseVersionReturn> pendingReturns = [];

    public List<CourseVersion> Stored { get; } = [];

    public int Commits { get; private set; }

    /// <summary>The committed tombstones of erased persons (#115); a test may seed one as if committed earlier.</summary>
    public List<ErasedPerson> ErasedPersons { get; } = [];

    /// <summary>The calls about a person, in order: "hold", "is-erased", and "forget" from the erasure's reviewer names.</summary>
    public List<string> PersonCalls { get; } = [];

    /// <summary>Loads of a version and the calls about a person, in the order they were made (#115).</summary>
    public List<string> Journal { get; } = [];

    /// <summary>Each person held, in the order held.</summary>
    public List<PersonIdentifier> Held { get; } = [];

    /// <summary>The commits made through <see cref="CommitOneOfSeveralAsync"/>, which <see cref="Commits"/> counts too.</summary>
    public int CommitsOfSeveral { get; private set; }

    /// <summary>The integration events published through the unit of work and committed with it.</summary>
    public List<IntegrationEvent> Published { get; } = [];

    /// <summary>The integration events of each commit, one entry per commit, in the order they were committed.</summary>
    public List<IReadOnlyList<IntegrationEvent>> PublishedPerCommit { get; } = [];

    /// <summary>The records of the returns added through the store and committed with the unit of work, in the order they were added.</summary>
    public List<CourseVersionReturn> Returns { get; } = [];

    public void Add(CourseVersion version) => added.Add(version);

    public void AddReturn(CourseVersionReturn record) => pendingReturns.Add(record);

    /// <summary>One page of the version's committed returns, newest first (then by id, newest first); none when no stored version has the id.</summary>
    public Task<PagedResult<EditorialCourseVersionReturnDto>?> ListReturnsAsync(
        CourseVersionIdentifier version,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        if (!Stored.Any(stored => stored.Id == version))
        {
            return Task.FromResult((PagedResult<EditorialCourseVersionReturnDto>?)null);
        }

        List<CourseVersionReturn> matching = [.. Returns
            .Where(record => record.Version == version)
            .OrderByDescending(record => record.ReturnedAt.Value)
            .ThenByDescending(record => record.Id.Value)];
        List<EditorialCourseVersionReturnDto> items = [.. matching
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .Select(record => record.ToDto())];
        var pagedResult = new PagedResult<EditorialCourseVersionReturnDto>(
            items,
            matching.Count,
            page.Value,
            pageSize.Value);
        return Task.FromResult((PagedResult<EditorialCourseVersionReturnDto>?)pagedResult);
    }

    public async Task<CourseVersionWithThumbnail?> FindDtoAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken) =>
        await FindAsync(id, cancellationToken) is { } version
            ? new CourseVersionWithThumbnail(version.ToDto(), version.Thumbnail)
            : null;

    /// <summary>The stored version itself, its content included: a caller that reads it is caught against PostgreSQL only.</summary>
    public Task<CourseVersion?> FindWithoutContentAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken) =>
        FindAsync(id, cancellationToken);

    public Task<CourseVersion?> FindAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken)
    {
        Journal.Add("load");
        return Find(id);
    }

    public Task<CourseVersion?> FindForUpdateAsync(
        CourseVersionIdentifier id,
        CancellationToken cancellationToken)
    {
        Journal.Add("load");
        return Find(id);
    }

    /// <summary>The committed version with that number for the course; what is added but not committed is not seen.</summary>
    public Task<CourseVersionIdentifier?> FindByNumberAsync(
        CourseIdentifier course,
        VersionNumber number,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.SingleOrDefault(version => version.Course == course && version.Number == number) is { } version
            ? version.Id
            : null);

    public Task<PagedResult<EditorialCourseVersionSummaryDto>> ListAsync(
        CourseVersionStatus? status,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken)
    {
        List<CourseVersion> matching = [.. Stored
            .Where(version => status is null || version.Status == status)
            .OrderBy(version => version.Title.Value, StringComparer.Ordinal)
            .ThenByDescending(version => version.Number.Value)
            .ThenBy(version => version.Id.Value)];
        List<EditorialCourseVersionSummaryDto> items = [.. matching
            .Skip(page.Skip(pageSize))
            .Take(pageSize.Value)
            .Select(version => version.ToSummaryDto())];
        var pagedResult = new PagedResult<EditorialCourseVersionSummaryDto>(
            items,
            matching.Count,
            page.Value,
            pageSize.Value);
        return Task.FromResult(pagedResult);
    }

    /// <summary>The course's published versions, as the stored ones themselves, for a command.</summary>
    public Task<IReadOnlyList<CourseVersion>> ListPublishedForUpdateAsync(
        CourseIdentifier course,
        CancellationToken cancellationToken)
    {
        List<CourseVersion> published = [.. Stored.Where(version => version.Course == course && version.Status == CourseVersionStatus.Published)];
        return Task.FromResult<IReadOnlyList<CourseVersion>>(published);
    }

    /// <summary>The course's published version (the newest, as the store in Infrastructure takes it), the stored one itself; none while the course has none.</summary>
    public Task<CourseVersion?> FindPublishedOfCourseAsync(
        CourseIdentifier course,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored
            .Where(version => version.Course == course && version.Status == CourseVersionStatus.Published)
            .OrderByDescending(version => version.Number.Value)
            .FirstOrDefault());

    /// <summary>
    /// The committed versions whose publish or retirement was announced, by course and then by version number; what is
    /// added but not committed is not seen.
    /// </summary>
    public Task<IReadOnlyList<CourseVersionIdentifier>> ListAnnouncedAsync(CancellationToken cancellationToken)
    {
        List<CourseVersionIdentifier> announced = [.. Stored
            .Where(version => version.PublishedAt is not null || version.RetiredAt is not null)
            .OrderBy(version => version.Course.Value)
            .ThenBy(version => version.Number.Value)
            .Select(version => version.Id)];
        return Task.FromResult<IReadOnlyList<CourseVersionIdentifier>>(announced);
    }

    public Task PublishAsync(IntegrationEvent integrationEvent)
    {
        pending.Add(integrationEvent);
        return Task.CompletedTask;
    }

    public Task HoldAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        PersonCalls.Add("hold");
        Journal.Add("hold");
        Held.Add(person);
        return Task.CompletedTask;
    }

    public Task<bool> IsErasedAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken)
    {
        PersonCalls.Add("is-erased");
        Journal.Add("is-erased");
        return Task.FromResult(ErasedPersons.Any(erased => erased.Person == person));
    }

    public void Add(ErasedPerson erased) => addedErasedPersons.Add(erased);

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        ErasedPersons.AddRange(addedErasedPersons);
        addedErasedPersons.Clear();
        Stored.AddRange(added);
        added.Clear();
        Published.AddRange(pending);
        PublishedPerCommit.Add([.. pending]);
        pending.Clear();
        Returns.AddRange(pendingReturns);
        pendingReturns.Clear();
        Commits++;
        return Task.CompletedTask;
    }

    /// <summary>Commits; nothing in memory can lose a race.</summary>
    public async Task<Result<Unit, LostRace>> TryCommitAsync(CancellationToken cancellationToken)
    {
        await CommitAsync(cancellationToken);
        return Unit.Value;
    }

    /// <summary>Nothing to roll back: no transaction is ever open.</summary>
    public Task RollbackAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task CommitOneOfSeveralAsync(CancellationToken cancellationToken)
    {
        CommitsOfSeveral++;
        return CommitAsync(cancellationToken);
    }

    private Task<CourseVersion?> Find(CourseVersionIdentifier id) =>
        Task.FromResult(Stored.SingleOrDefault(version => version.Id == id));
}

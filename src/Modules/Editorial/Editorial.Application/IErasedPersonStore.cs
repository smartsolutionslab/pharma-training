using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// The persons erased in Editorial (#115), as name-free tombstones; implemented in its Infrastructure project. What is
/// added is saved when the module's unit of work commits.
/// </summary>
public interface IErasedPersonStore
{
    /// <summary>
    /// Holds the person until the unit of work commits or is discarded, so that an erasure of the person and a write of
    /// their name (an approval, a return, a copy into the next version) run one after the other. Call it before reading
    /// anything of the person.
    /// </summary>
    Task HoldAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken);

    Task<bool> IsErasedAsync(
        PersonIdentifier person,
        CancellationToken cancellationToken);

    void Add(ErasedPerson erased);
}

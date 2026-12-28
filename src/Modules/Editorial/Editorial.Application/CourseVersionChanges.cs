using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// The frame of a command that changes one course version: load it for update, change it, commit with
/// <see cref="IEditorialUnitOfWork.TryCommitAsync"/>, and answer a lost race as the version having changed (ADR 0002).
/// A version the store does not find is not found; a change that fails is answered as it is, and nothing is committed.
/// Whatever the command checks before the load stays in its handler, before the call.
/// </summary>
public static class CourseVersionChanges
{
    extension(ICourseVersionStore versions)
    {
        /// <summary>Loads the version for update, runs <paramref name="change"/> on it and commits the change.</summary>
        public Task<Result<TValue>> ChangeAsync<TValue>(
            IEditorialUnitOfWork unitOfWork,
            CourseVersionIdentifier id,
            Func<CourseVersion, Result<TValue>> change,
            CancellationToken cancellationToken)
            where TValue : notnull
        {
            Ensure.That(change).IsNotNull();

            return versions.ChangeAsync(
                unitOfWork,
                id,
                version => Task.FromResult(change(version)),
                cancellationToken);
        }

        /// <summary>
        /// Loads the version for update, runs <paramref name="change"/> on it, which may ask other services and publish
        /// through the unit of work before the commit, and commits what it changed.
        /// </summary>
        public async Task<Result<TValue>> ChangeAsync<TValue>(
            IEditorialUnitOfWork unitOfWork,
            CourseVersionIdentifier id,
            Func<CourseVersion, Task<Result<TValue>>> change,
            CancellationToken cancellationToken)
            where TValue : notnull
        {
            Ensure.That(versions).IsNotNull();
            Ensure.That(unitOfWork).IsNotNull();
            Ensure.That(id).IsNotNull();
            Ensure.That(change).IsNotNull();

            var version = await versions.FindForUpdateAsync(id, cancellationToken);
            if (version is null) return CourseVersionFailures.NotFound(id.Value);

            return await change(version) switch
            {
                ApiError error => error,
                TValue value => await unitOfWork.TryCommitAsync(cancellationToken) switch
                {
                    LostRace race => CourseVersionFailures.LostRace(race, id.Value),
                    Unit => value,
                },
            };
        }
    }
}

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
        public Task<Result<TValue, ApiError>> ChangeAsync<TValue>(
            IEditorialUnitOfWork unitOfWork,
            CourseVersionId id,
            Func<CourseVersion, Result<TValue, ApiError>> change,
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
        public async Task<Result<TValue, ApiError>> ChangeAsync<TValue>(
            IEditorialUnitOfWork unitOfWork,
            CourseVersionId id,
            Func<CourseVersion, Task<Result<TValue, ApiError>>> change,
            CancellationToken cancellationToken)
            where TValue : notnull
        {
            Ensure.That(versions).IsNotNull();
            Ensure.That(unitOfWork).IsNotNull();
            Ensure.That(id).IsNotNull();
            Ensure.That(change).IsNotNull();

            var found = await versions.FindForUpdateAsync(id, cancellationToken);
            if (!found.HasValue) return Failure(CourseVersionFailures.NotFound(id.Value));

            var changed = await change(found.Value);
            if (changed.IsFailure) return Failure(changed.Error);

            var saved = await unitOfWork.TryCommitAsync(cancellationToken);
            if (saved.IsFailure) return Failure(CourseVersionFailures.LostRace(saved.Error, id.Value));

            return Success(changed.Value);
        }
    }
}

using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;

/// <summary>
/// Stores that Editorial retired a course version, once, whether the version has arrived yet or not: the version reads
/// as retired whenever it does.
/// </summary>
public sealed class CourseVersionRetiredV1Consumer(
    ICourseVersionStore versions,
    ICatalogUnitOfWork unitOfWork)
{
    public async Task HandleAsync(
        CourseVersionRetiredV1 message,
        CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(message.CourseId).IsNotEmpty();
        Ensure.That(message.CourseVersionId).IsNotEmpty();

        var id = message.ToCourseVersionIdentifier();
        if (await versions.IsRetiredAsync(id, cancellationToken)) return;

        var retirement = CourseVersionRetirement.Of(
            id,
            message.ToCourseIdentifier());
        versions.Add(retirement);
        await unitOfWork.CommitAsync(cancellationToken);
    }
}

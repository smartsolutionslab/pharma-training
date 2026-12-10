using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>
/// Records Editorial's part of an erasure as its step <c>editorial</c> (#115).
/// <see cref="ErasureStepCompletion"/> records it, idempotent by the erasure's state; an erasure Organisation does not
/// know is logged and dropped.
/// </summary>
public sealed partial class EditorialErasureCompletedV1Consumer(
    IErasureStore erasures,
    IOrganisationUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<EditorialErasureCompletedV1Consumer> logger)
{
    private static readonly ErasureModule Editorial = ErasureModule.From("editorial");

    private readonly IErasureStore erasures = erasures;
    private readonly IOrganisationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;
    private readonly ILogger<EditorialErasureCompletedV1Consumer> logger = logger;

    public async Task HandleAsync(
        EditorialErasureCompletedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.ErasureId).IsNotEmpty();

        var recorded = await ErasureStepCompletion.RecordAsync(
            erasures,
            unitOfWork,
            time,
            Editorial,
            message.ErasureId,
            cancellationToken);
        if (!recorded)
        {
            ErasureUnknown(logger, message.ErasureId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No erasure {Erasure} is logged; Editorial's completion is dropped.")]
    private static partial void ErasureUnknown(
        ILogger logger,
        Guid erasure);
}

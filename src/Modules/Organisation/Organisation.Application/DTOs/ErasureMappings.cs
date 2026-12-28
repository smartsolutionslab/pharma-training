using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

/// <summary>An erasure becomes its DTO here, and only here: its steps by completion, then module.</summary>
public static class ErasureMappings
{
    extension(Erasure erasure)
    {
        public OrganisationErasureDto ToDto()
        {
            Ensure.That(erasure).IsNotNull();

            var (confirmation, handledAt) = erasure.ConfirmationState switch
            {
                PendingConfirmation => (ErasureConfirmation.Pending, (DateTimeOffset?)null),
                HandledConfirmation handled => (handled.Outcome, handled.HandledAt.Value),
            };
            return new OrganisationErasureDto(
                erasure.Id.Value,
                erasure.RequestedAt.Value,
                erasure.RequestedBy.Value,
                confirmation == ErasureConfirmation.Mailed,
                confirmation.ToDto(),
                handledAt,
                [.. erasure.Steps
                    .OrderBy(step => step.CompletedAt)
                    .ThenBy(step => step.Module.Value, StringComparer.Ordinal)
                    .Select(step => step.ToDto())]);
        }
    }

    extension(ErasureStep step)
    {
        public OrganisationErasureStepDto ToDto()
        {
            Ensure.That(step).IsNotNull();

            return new OrganisationErasureStepDto(step.Module.Value, step.CompletedAt.Value);
        }
    }
}

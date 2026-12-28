using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// Reads an erasure through its states: as the one state a test expects, failing the test for any other, or what it holds
/// in whatever state it is, none (or <see cref="ErasureConfirmation.Pending"/>) where that state holds no such thing.
/// </summary>
internal static class ErasureStates
{
    extension(Erasure erasure)
    {
        public PendingErasure Pending() =>
            erasure.State is PendingErasure pending
                ? pending
                : throw new ShouldAssertException("The erasure should be pending but is completed.");

        public HandledConfirmation Handled() =>
            erasure.ConfirmationState is HandledConfirmation handled
                ? handled
                : throw new ShouldAssertException("The erasure's confirmation should be handled but is pending.");

        public PersonIdentifier? Person() => erasure.State switch
        {
            PendingErasure pending => pending.Person,
            CompletedErasure => null,
        };

        public ErasureConfirmation Confirmation() => erasure.ConfirmationState switch
        {
            PendingConfirmation => ErasureConfirmation.Pending,
            HandledConfirmation handled => handled.Outcome,
        };

        public Timestamp? ConfirmationHandledAt() => erasure.ConfirmationState switch
        {
            PendingConfirmation => null,
            HandledConfirmation handled => handled.HandledAt,
        };
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>
/// The bytes of a claim-checked document's copy are not the ones its claim check names. The copy is create-only, so every
/// retry reads the same bytes: as an <see cref="IPermanentMessageFailure"/> the message is dead-lettered at once.
/// </summary>
public sealed class ClaimCheckMismatchException : InvalidOperationException, IPermanentMessageFailure
{
    public ClaimCheckMismatchException()
    {
    }

    public ClaimCheckMismatchException(string message)
        : base(message)
    {
    }
}

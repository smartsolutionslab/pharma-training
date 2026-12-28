namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>
/// How an upload of one type starts: its first <see cref="Length"/> bytes, read from the stored blob, tell whether it is
/// what its type says. The check itself is the upload rule's own, so only the module asks it.
/// </summary>
public sealed class UploadSignature
{
    private readonly Func<ReadOnlyMemory<byte>, bool> matches;

    internal UploadSignature(
        UploadSignatureLength length,
        Func<ReadOnlyMemory<byte>, bool> matches)
    {
        Ensure.That(length).IsNotNull();
        Ensure.That(matches).IsNotNull();

        Length = length;
        this.matches = matches;
    }

    public UploadSignatureLength Length { get; }

    /// <summary>Whether the leading bytes read are those of the type.</summary>
    internal bool Matches(ReadOnlyMemory<byte> start) => matches(start);
}

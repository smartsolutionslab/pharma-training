namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>The bytes of the module's own copy of a claim-checked document, their SHA-256 checked.</summary>
/// <param name="Bytes">The document's bytes.</param>
public sealed record ClaimCheckContent(ReadOnlyMemory<byte> Bytes);

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

/// <summary>What a claim-check read found: the document's bytes, or a source that expired before the module copied it.</summary>
public union ClaimCheckRead(
    ClaimCheckContent,
    ClaimCheckExpired);

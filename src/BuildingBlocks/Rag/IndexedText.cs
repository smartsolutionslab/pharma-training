namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

/// <summary>
/// A record to index: the key it is stored under and the text its embedding is made from. Its text is sent to the
/// embeddings provider and returned to whoever searches the module's index.
/// </summary>
public sealed record IndexedText(
    string Key,
    string Text);

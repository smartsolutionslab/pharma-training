namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// The one place that turns a content document (<see cref="CourseVersionContentV1"/>) into bytes and back, and hashes
/// them (#547, docs/adr/0054): System.Text.Json's web defaults, no indentation, deterministic for a given document.
/// </summary>
public static class ContentDocuments
{
    public static byte[] Serialize<T>(T document) => throw new NotImplementedException();

    public static T Deserialize<T>(ReadOnlySpan<byte> bytes) => throw new NotImplementedException();

    public static string Sha256Of(ReadOnlySpan<byte> bytes) => throw new NotImplementedException();
}

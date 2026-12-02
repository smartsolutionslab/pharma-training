using System.Security.Cryptography;
using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>
/// The one place that turns a content document (<see cref="CourseVersionContentV1"/>) into bytes and back, and hashes
/// them (#547, docs/adr/0054): System.Text.Json's web defaults, no indentation, deterministic for a given document.
/// </summary>
public static class ContentDocuments
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    /// <summary>The document's UTF-8 JSON: camelCase names, enums by their own converters, no indentation.</summary>
    public static byte[] Serialize<T>(T document) => JsonSerializer.SerializeToUtf8Bytes(document, Options);

    /// <summary>The document <see cref="Serialize{T}"/> wrote; JSON that holds none (<c>null</c>) throws a <see cref="JsonException"/>.</summary>
    public static T Deserialize<T>(ReadOnlySpan<byte> bytes) =>
        JsonSerializer.Deserialize<T>(
            bytes,
            Options) ?? throw new JsonException($"The content document holds no {typeof(T).Name}.");

    /// <summary>The SHA-256 of the bytes, 64 lower-case hex characters.</summary>
    public static string Sha256Of(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}

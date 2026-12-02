using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// Reads a small JSON body by hand rather than binding it, so that a value the converters cannot read is refused with the
/// module's code like a missing or undefined one, instead of the framework's bare 400: the uploads of a chapter's file
/// and of a thumbnail (#503).
/// </summary>
internal static class StrictJsonBody
{
    /// <summary>
    /// The most bytes a route reads of a body it reads with <see cref="ReadAsync"/>. The body is read whole into a string
    /// before it is parsed, and a request is a few bytes of JSON, so a larger one is refused by the server (413) rather
    /// than read into memory.
    /// </summary>
    public const int Limit = 4096;

    /// <summary>
    /// The charset of a body that names none, JSON's own, refusing invalid bytes rather than replacing them. Its preamble
    /// is the UTF-8 byte-order mark, so the reader skips one that leads the body instead of handing it to the parser.
    /// </summary>
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(
        encoderShouldEmitUTF8Identifier: true,
        throwOnInvalidBytes: true);

    /// <summary>
    /// The body, or null when it is no JSON, names a charset that is empty or one the host cannot decode (unknown, or
    /// refused like UTF-7), cannot be decoded in the charset it names, or holds a value the request's converters cannot
    /// read. The charset is read the way RFC 9110 allows, quoted or not, and the body is decoded in that same charset
    /// here, so the check and the read cannot disagree. An enum the body leaves out reads as 0; a converter that also
    /// reads numbers leaves an undefined one to the caller's check.
    /// </summary>
    public static async Task<TRequest?> ReadAsync<TRequest>(
        HttpRequest http,
        JsonSerializerOptions options,
        CancellationToken cancellationToken)
        where TRequest : class
    {
        if (!http.HasJsonContentType() || !TryGetEncoding(http, out var encoding)) return null;

        try
        {
            using var reader = new StreamReader(
                http.Body,
                encoding,
                detectEncodingFromByteOrderMarks: false,
                leaveOpen: true);
            var text = await reader.ReadToEndAsync(cancellationToken);
            return JsonSerializer.Deserialize<TRequest>(text, options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// The encoding the content type names, UTF-8 when it names none. False for a charset that is empty (<c>""</c>), one
    /// the host does not know, or one it refuses to decode (UTF-7), which reading the body with the framework would answer
    /// with a 500. The decoder throws on invalid bytes rather than replacing them.
    /// </summary>
    private static bool TryGetEncoding(
        HttpRequest http,
        out Encoding encoding)
    {
        encoding = StrictUtf8;
        var charset = MediaTypeHeaderValue.Parse(http.ContentType).Charset;
        if (!charset.HasValue) return true;

        var name = HeaderUtilities.RemoveQuotes(charset).Trim();
        if (name.Length == 0) return false;

        try
        {
            encoding = Encoding.GetEncoding(
                name.ToString(),
                EncoderFallback.ExceptionFallback,
                DecoderFallback.ExceptionFallback);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }
}

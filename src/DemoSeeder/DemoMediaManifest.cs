using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>
/// The media manifest (docs/adr/0056): every stock video and image the seed may upload, embedded in the seeder as
/// <c>demo-media.json</c> (<c>{ "items": [ ... ] }</c>). <see cref="Validate"/> answers every problem of every item, each
/// naming the item's id and the field by its name in the JSON: a source page on Pexels or Pixabay, an https download on one
/// of the stock CDNs, an author, one of the two licences with its own URL, the day and the person who checked it, a sha256
/// and a length within the kind's limit, a video's duration and size, and no id, download or sha256 twice.
/// </summary>
public sealed class DemoMediaManifest(IReadOnlyList<DemoMedia> items)
{
    public const string PexelsLicense = "Pexels License";

    public const string PixabayLicense = "Pixabay Content License";

    /// <summary>
    /// The most bytes of a video: 1080p clips of up to 30 seconds, the owner's decision on #505 (2026-12-02, docs/adr/0056);
    /// the largest pinned clip has about 12.6 MB.
    /// </summary>
    public const long MostVideoBytes = 16_000_000;

    /// <summary>Editorial's limit for a thumbnail (ThumbnailUploads.MaxBytes, 2 MiB).</summary>
    public const long MostImageBytes = 2_097_152;

    public const int MostVideoSeconds = 30;

    /// <summary>The most pixels of a video's longer side, landscape or portrait (1080p, #505).</summary>
    public const int MostVideoLongSide = 1920;

    /// <summary>The most pixels of a video's shorter side, landscape or portrait (1080p, #505).</summary>
    public const int MostVideoShortSide = 1080;

    private const string ResourceName = "demo-media.json";

    private static readonly Dictionary<string, string> LicenseUrls = new(StringComparer.Ordinal)
    {
        [PexelsLicense] = "https://www.pexels.com/license/",
        [PixabayLicense] = "https://pixabay.com/service/license-summary/",
    };

    private static readonly string[] SourceHosts = ["www.pexels.com", "pixabay.com"];

    private static readonly string[] DownloadHosts = ["videos.pexels.com", "images.pexels.com", "cdn.pixabay.com"];

    private static readonly string[] ImageTypes = ["image/jpeg", "image/png", "image/webp"];

    private static readonly Lazy<DemoMediaManifest> EmbeddedManifest = new(Load);

    /// <summary>The manifest embedded in the seeder.</summary>
    public static DemoMediaManifest Embedded => EmbeddedManifest.Value;

    public IReadOnlyList<DemoMedia> Items { get; } = items;

    public IReadOnlyList<DemoMediaProblem> Validate(DateOnly today)
    {
        List<DemoMediaProblem> problems = [];
        foreach (var item in Items)
        {
            problems.AddRange(ProblemsOf(item, today));
        }

        Unique(problems, item => item.Id, "id");
        Unique(problems, item => item.Download, "download");
        Unique(problems, item => item.Sha256, "sha256");
        return problems;
    }

    /// <summary>The embedded manifest, parsed; a document that is not one stops the seeder before anything runs.</summary>
    internal static DemoMediaManifest Parse(string json)
    {
        var root = JsonNode.Parse(json) ?? throw new JsonException("The media manifest is empty.");
        return new DemoMediaManifest([.. Json.Items(root, "items").Select(Item)]);
    }

    private static DemoMediaManifest Load() => Parse(EmbeddedResource.Read(ResourceName));

    private static DemoMedia Item(JsonNode node)
    {
        var kind = Json.Text(node, "kind");
        return new DemoMedia(
            Id: Json.Text(node, "id") ?? throw new JsonException("A media item has no id."),
            Kind: Enum.TryParse<DemoMediaKind>(
                kind,
                ignoreCase: false,
                out var parsed) && Enum.IsDefined(parsed) ? parsed : throw new JsonException($"A media item's kind '{kind}' is neither Video nor Image."),
            ContentType: Json.Text(node, "contentType"),
            Title: Json.Text(node, "title"),
            SourcePage: Json.Text(node, "sourcePage"),
            Download: Json.Text(node, "download"),
            Author: Json.Text(node, "author"),
            AuthorPage: Json.Text(node, "authorPage"),
            License: Json.Text(node, "license"),
            LicenseUrl: Json.Text(node, "licenseUrl"),
            CheckedOn: DateOnly.TryParseExact(
                Json.Text(node, "checkedOn"),
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var checkedOn) ? checkedOn : null,
            CheckedBy: Json.Text(node, "checkedBy"),
            Sha256: Json.Text(node, "sha256"),
            Bytes: node["bytes"] is JsonValue bytes && bytes.TryGetValue<long>(out var length) ? length : 0,
            DurationSeconds: Number(node, "durationSeconds"),
            Width: Number(node, "width"),
            Height: Number(node, "height"));
    }

    private static int? Number(
        JsonNode node,
        string name) => node[name] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;

    private static IEnumerable<DemoMediaProblem> ProblemsOf(
        DemoMedia item,
        DateOnly today)
    {
        DemoMediaProblem Problem(
            string field,
            string reason) => new(item.Id, field, reason);

        if (!IsId(item.Id))
        {
            yield return Problem("id", "must be 3 to 60 lower-case letters, digits and dashes");
        }

        if (!Enum.IsDefined(item.Kind))
        {
            yield return Problem("kind", "must be Video or Image");
        }

        var video = item.Kind == DemoMediaKind.Video;
        if (video ? item.ContentType != "video/mp4" : !ImageTypes.Contains(item.ContentType, StringComparer.Ordinal))
        {
            yield return Problem(
                "contentType",
                video ? "must be video/mp4 for a video" : "must be image/jpeg, image/png or image/webp for an image");
        }

        if (string.IsNullOrWhiteSpace(item.Title))
        {
            yield return Problem("title", "must say what the item shows");
        }

        if (!IsHttpsOn(item.SourcePage, SourceHosts))
        {
            yield return Problem("sourcePage", "must be the item's https page on www.pexels.com or pixabay.com");
        }

        if (!IsHttpsOn(item.Download, DownloadHosts))
        {
            yield return Problem(
                "download",
                "must be an https URL on videos.pexels.com, images.pexels.com or cdn.pixabay.com, without credentials or port");
        }

        if (string.IsNullOrWhiteSpace(item.Author))
        {
            yield return Problem("author", "must name the item's author");
        }

        if (item.AuthorPage is not null && !(Uri.TryCreate(
            item.AuthorPage,
            UriKind.Absolute,
            out var authorPage) && authorPage.Scheme == Uri.UriSchemeHttps))
        {
            yield return Problem("authorPage", "must be an https URL or null");
        }

        if (item.License is null || !LicenseUrls.TryGetValue(item.License, out var licenseUrl))
        {
            yield return Problem("license", $"must be {PexelsLicense} or {PixabayLicense}");
        }
        else if (item.LicenseUrl != licenseUrl)
        {
            yield return Problem("licenseUrl", $"must be {licenseUrl} for the {item.License}");
        }

        if (item.CheckedOn is not { } checkedOn || checkedOn > today)
        {
            yield return Problem("checkedOn", "must be the day the licence was checked, not after today");
        }

        if (string.IsNullOrWhiteSpace(item.CheckedBy))
        {
            yield return Problem("checkedBy", "must name who checked the licence and looked for brands and logos");
        }

        if (item.Sha256 is not { Length: 64 } sha256 || !sha256.All(character => char.IsAsciiDigit(character) || character is >= 'a' and <= 'f'))
        {
            yield return Problem("sha256", "must be 64 lower-case hex characters");
        }

        var mostBytes = video ? MostVideoBytes : MostImageBytes;
        if (item.Bytes < 1 || item.Bytes > mostBytes)
        {
            yield return Problem("bytes", $"must be 1 to {mostBytes.ToString(CultureInfo.InvariantCulture)}");
        }

        if (video && item.DurationSeconds is not (>= 1 and <= MostVideoSeconds))
        {
            yield return Problem("durationSeconds", $"must be 1 to {MostVideoSeconds} for a video");
        }

        if (!video && item.DurationSeconds is not null)
        {
            yield return Problem("durationSeconds", "must be absent for an image");
        }

        if (video)
        {
            foreach (var (field, reason) in SizeProblems(item.Width, item.Height))
            {
                yield return Problem(field, reason);
            }
        }
    }

    /// <summary>
    /// A video is at most 1080p either way round: its longer side at most <see cref="MostVideoLongSide"/> and its shorter
    /// side at most <see cref="MostVideoShortSide"/>; each side that breaks the rule is named.
    /// </summary>
    private static IEnumerable<(string Field, string Reason)> SizeProblems(
        int? width,
        int? height)
    {
        if (width is not >= 1)
        {
            yield return ("width", "must be at least 1 for a video");
        }

        if (height is not >= 1)
        {
            yield return ("height", "must be at least 1 for a video");
        }

        if (width is not >= 1 || height is not >= 1)
        {
            yield break;
        }

        var portrait = height.Value > width.Value;
        var widthLimit = portrait ? MostVideoShortSide : MostVideoLongSide;
        var heightLimit = portrait ? MostVideoLongSide : MostVideoShortSide;
        if (width.Value > widthLimit)
        {
            yield return ("width", $"must be at most {widthLimit} for a {(portrait ? "portrait" : "landscape")} video ({MostVideoLongSide} × {MostVideoShortSide} either way round)");
        }

        if (height.Value > heightLimit)
        {
            yield return ("height", $"must be at most {heightLimit} for a {(portrait ? "portrait" : "landscape")} video ({MostVideoLongSide} × {MostVideoShortSide} either way round)");
        }
    }

    private static bool IsId(string id) =>
        id.Length is >= 3 and <= 60 && id.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '-');

    private static bool IsHttpsOn(
        string? value,
        string[] hosts) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && uri.IsDefaultPort
        && uri.UserInfo.Length == 0
        && hosts.Contains(uri.Host, StringComparer.Ordinal);

    private void Unique(
        List<DemoMediaProblem> problems,
        Func<DemoMedia, string?> field,
        string name)
    {
        var repeated = Items.Where(item => field(item) is not null).GroupBy(
            field,
            StringComparer.Ordinal).Where(group => group.Count() > 1);
        foreach (var group in repeated)
        {
            problems.AddRange(group.Skip(1).Select(item => new DemoMediaProblem(
                item.Id,
                name,
                $"is the {name} of another item too")));
        }
    }
}

using System.Collections.Concurrent;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The demo seeder's <c>DemoSeeder:MediaMirror</c> for tests (docs/adr/0056): Kestrel on a loopback port that answers
/// <c>GET /{id}</c> with synthetic bytes instead of the stock media, so a seed run in CI never reaches Pexels or Pixabay.
/// A video item (its id names <c>-video-</c>) gets the smallest bytes Editorial accepts as an MP4 (an <c>ftyp</c> box with
/// an MP4 major brand), any other item a JPEG's leading bytes. Each id asked for goes into <see cref="Requested"/>.
/// </summary>
internal sealed class SyntheticMediaMirror : IAsyncDisposable
{
    private static readonly byte[] Video = [0, 0, 0, 24, .. Encoding.ASCII.GetBytes("ftypmp42"), 0, 0, 0, 0, .. Encoding.ASCII.GetBytes("mp42isom")];

    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 0xE0, 0, 16, .. Encoding.ASCII.GetBytes("JFIF"), 0, 1, 1, 0, 0, 1, 0, 1, 0, 0, 0xFF, 0xD9];

    private readonly WebApplication host;

    private SyntheticMediaMirror(WebApplication host)
    {
        this.host = host;
    }

    /// <summary>Every media id the seeder asked the mirror for, in the order asked.</summary>
    public ConcurrentQueue<string> Requested { get; } = new();

    /// <summary>The mirror's address, the value of <c>DemoSeeder:MediaMirror</c>.</summary>
    public string Address => host.Urls.First();

    public static async Task<SyntheticMediaMirror> StartAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var host = builder.Build();
        var mirror = new SyntheticMediaMirror(host);
        host.MapGet("/{id}", (string id) =>
        {
            mirror.Requested.Enqueue(id);
            return id.Contains("-video-", StringComparison.Ordinal)
                ? Results.Bytes(Video, "video/mp4")
                : Results.Bytes(Image, "image/jpeg");
        });
        await host.StartAsync(cancellationToken);
        return mirror;
    }

    public async ValueTask DisposeAsync() => await host.DisposeAsync();
}

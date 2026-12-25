using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage.Tests;

/// <summary>
/// #547 (docs/adr/0054): a consumer reads a claim-checked document from its own copy once it has one, so a retry or a
/// replay never needs the source again; without one it copies while the source's URL has more than a minute left, and
/// answers expired otherwise without asking the storage service to copy; bytes whose hash is not the claim check's are a
/// permanent failure. The module's own container is substituted: it crosses the process boundary.
/// </summary>
public class ClaimCheckReadsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

    private static readonly BlobName Copy = BlobName.From("course-versions/0193a1b2-0000-7000-8000-000000000001/content-aaaa.json");

    private static readonly byte[] Document = "{\"courseVersionId\":\"0193a1b2-0000-7000-8000-000000000001\",\"chapters\":[]}"u8.ToArray();

    private static readonly string DocumentHash = Convert.ToHexStringLower(SHA256.HashData(Document));

    private readonly IStoredBlobs storedBlobs = Substitute.For<IStoredBlobs>();

    private readonly IBlobReads reads = Substitute.For<IBlobReads>();

    private readonly IBlobCopies copies = Substitute.For<IBlobCopies>();

    private readonly FakeTimeProvider time = new(Noon);

    [Fact]
    public async Task The_own_copy_is_read_without_copying_even_when_the_source_has_expired()
    {
        HoldsTheCopy();
        reads.OpenReadAsync(Copy, Arg.Any<CancellationToken>()).Returns(_ => new MemoryStream(Document));

        var read = await Reads().ReadAsync(
            Source(Noon.AddDays(-3)),
            DocumentHash,
            Copy,
            TestContext.Current.CancellationToken);

        BytesOf(read).ShouldBe(Document);
        await copies.DidNotReceive().CopyFromAsync(
            Arg.Any<BlobUrl>(),
            Arg.Any<BlobName>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(-3 * 24 * 60 * 60)]
    [InlineData(0)]
    [InlineData(59)]
    [InlineData(60)]
    public async Task Without_a_copy_a_source_expiring_within_a_minute_answers_expired_and_copies_nothing(int secondsLeft)
    {
        HoldsNoCopy();

        var read = await Reads().ReadAsync(
            Source(Noon.AddSeconds(secondsLeft)),
            DocumentHash,
            Copy,
            TestContext.Current.CancellationToken);

        read.Value.ShouldBeOfType<ClaimCheckExpired>();
        await copies.DidNotReceive().CopyFromAsync(
            Arg.Any<BlobUrl>(),
            Arg.Any<BlobName>(),
            Arg.Any<CancellationToken>());
        await reads.DidNotReceive().OpenReadAsync(Arg.Any<BlobName>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task The_expiry_is_read_from_the_time_provider()
    {
        HoldsNoCopy();
        var source = Source(Noon.AddMinutes(15));
        time.Advance(TimeSpan.FromMinutes(14));

        var read = await Reads().ReadAsync(source, DocumentHash, Copy, TestContext.Current.CancellationToken);

        read.Value.ShouldBeOfType<ClaimCheckExpired>();
        await copies.DidNotReceive().CopyFromAsync(
            Arg.Any<BlobUrl>(),
            Arg.Any<BlobName>(),
            Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(61)]
    [InlineData(15 * 60)]
    public async Task Without_a_copy_a_valid_source_is_copied_then_the_copy_is_read(int secondsLeft)
    {
        HoldsNoCopy();
        var source = Source(Noon.AddSeconds(secondsLeft));
        copies.CopyFromAsync(source, Copy, Arg.Any<CancellationToken>()).Returns(BlobCopyOutcome.Copied);
        reads.OpenReadAsync(Copy, Arg.Any<CancellationToken>()).Returns(_ => new MemoryStream(Document));

        var read = await Reads().ReadAsync(source, DocumentHash, Copy, TestContext.Current.CancellationToken);

        BytesOf(read).ShouldBe(Document);
        Received.InOrder(() =>
        {
            copies.CopyFromAsync(source, Copy, Arg.Any<CancellationToken>());
            reads.OpenReadAsync(Copy, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task A_copy_another_delivery_made_first_is_read_as_well()
    {
        HoldsNoCopy();
        var source = Source(Noon.AddMinutes(10));
        copies.CopyFromAsync(source, Copy, Arg.Any<CancellationToken>()).Returns(BlobCopyOutcome.AlreadyThere);
        reads.OpenReadAsync(Copy, Arg.Any<CancellationToken>()).Returns(_ => new MemoryStream(Document));

        var read = await Reads().ReadAsync(source, DocumentHash, Copy, TestContext.Current.CancellationToken);

        BytesOf(read).ShouldBe(Document);
    }

    [Fact]
    public async Task A_copy_whose_bytes_do_not_match_the_hash_throws_a_permanent_failure()
    {
        HoldsTheCopy();
        reads.OpenReadAsync(
            Copy,
            Arg.Any<CancellationToken>()).Returns(_ => new MemoryStream("{\"tampered\":true}"u8.ToArray()));

        var failure = await Should.ThrowAsync<ClaimCheckMismatchException>(() => Reads().ReadAsync(
            Source(Noon.AddMinutes(10)),
            DocumentHash,
            Copy,
            TestContext.Current.CancellationToken));

        failure.ShouldBeAssignableTo<IPermanentMessageFailure>();
        failure.Message.ShouldContain(Copy.Value);
    }

    [Fact]
    public async Task A_fresh_copy_whose_bytes_do_not_match_the_hash_throws_a_permanent_failure()
    {
        HoldsNoCopy();
        var source = Source(Noon.AddMinutes(10));
        copies.CopyFromAsync(source, Copy, Arg.Any<CancellationToken>()).Returns(BlobCopyOutcome.Copied);
        reads.OpenReadAsync(Copy, Arg.Any<CancellationToken>()).Returns(_ => new MemoryStream(Document));

        await Should.ThrowAsync<ClaimCheckMismatchException>(() => Reads().ReadAsync(
            source,
            new string('0', 64),
            Copy,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_failing_copy_is_thrown_to_be_retried()
    {
        HoldsNoCopy();
        var source = Source(Noon.AddMinutes(10));
        copies.CopyFromAsync(
            source,
            Copy,
            Arg.Any<CancellationToken>()).Returns(Task.FromException<BlobCopyOutcome>(new IOException("The storage service is unreachable.")));

        await Should.ThrowAsync<IOException>(() => Reads().ReadAsync(
            source,
            DocumentHash,
            Copy,
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Claim_check_reads_are_registered_once_per_host_and_resolve_without_a_connection_string()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider());

        services.AddModuleBlobStorage(configuration);
        services.AddModuleBlobStorage(configuration);

        services.Count(service => service.ServiceType == typeof(IClaimCheckReads)).ShouldBe(1);
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IClaimCheckReads>().ShouldBeOfType<ClaimCheckReads>();
    }

    private static BlobUrl Source(DateTimeOffset expiresAt) =>
        new(
            new Uri("http://127.0.0.1:10000/devstoreaccount1/editorial-blobs/course-versions/0193a1b2-0000-7000-8000-000000000001/published/content-aaaa.json?sp=r&sig=fake"),
            expiresAt);

    private static byte[] BytesOf(ClaimCheckRead read) =>
        read switch
        {
            ClaimCheckContent content => content.Bytes.ToArray(),
            ClaimCheckExpired => throw new ShouldAssertException("The read answered expired, not the document's bytes."),
        };

    private ClaimCheckReads Reads() => new(storedBlobs, reads, copies, time);

    private void HoldsTheCopy()
    {
        var storedBlob = new StoredBlob(
            Copy,
            "application/json",
            Document.Length,
            IsBlockBlob: true,
            ETag: "\"0x8DD\"",
            IsCopy: true);

        storedBlobs.FindAsync(Copy, Arg.Any<CancellationToken>())
            .Returns(Option<StoredBlob>.Some(storedBlob));
    }

    private void HoldsNoCopy() =>
        storedBlobs.FindAsync(Copy, Arg.Any<CancellationToken>()).Returns(Option<StoredBlob>.None);
}

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Commands.PurgeErasedCertificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Documents;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Erasures;

/// <summary>
/// The purge of erased persons' retained certificates (#115, slice 5; the owner's decision of 25 November 2026): every
/// pass looks again at each tombstoned person who still holds a certificate and deletes, PDF first and row with the
/// commit, every certificate of theirs no covering pharmacy still keeps under its current retention period (docs/adr/0039,
/// the longest covering period wins, the default five years where a pharmacy chose none), the rule the erasure applies.
/// Each person is held from the first read of theirs to their commit, as the erasure holds them. Nothing is published.
/// </summary>
public class PurgeErasedCertificatesHandlerTests
{
    private static readonly DateTimeOffset MembershipStart = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Issued = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly List<string> journal = [];
    private readonly InMemoryCertificateStore certificates = new();
    private readonly InMemoryMembershipStore memberships = new();
    private readonly InMemoryPharmacyRetentionStore retention = new();
    private readonly InMemoryErasedPersonStore erased;
    private readonly RecordingBlobDeletes blobs;
    private readonly ErasureUnitOfWork unitOfWork;
    private readonly FakeTimeProvider time = new(Issued);
    private readonly FakeLogger<PurgeErasedCertificatesHandler> logger = new();
    private readonly PersonIdentifier person = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly PersonIdentifier otherPerson = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly PharmacyIdentifier pharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());
    private readonly PharmacyIdentifier otherPharmacy = PharmacyIdentifier.From(Guid.CreateVersion7());

    public PurgeErasedCertificatesHandlerTests()
    {
        certificates.Journal = journal;
        memberships.Journal = journal;
        erased = new InMemoryErasedPersonStore(journal, certificates) { RefusesNestedHolds = true };
        blobs = new RecordingBlobDeletes(journal);
        unitOfWork = new ErasureUnitOfWork(certificates, memberships, erased, journal);
    }

    /// <summary>
    /// The pharmacy kept certificates ten years when the person was erased, so their seven-year-old one was retained; it
    /// has since cut its period to five, so no pharmacy keeps it any longer and the next pass deletes it, PDF first.
    /// </summary>
    [Fact]
    public async Task A_retained_certificate_is_removed_with_its_pdf_once_its_covering_pharmacys_period_ran_out()
    {
        retention.Keep(pharmacy, 10);
        Member(person, pharmacy, MembershipStart);
        var retained = Stored(Issue(person, Issued));
        erased.Tombstone(person, Issued.AddYears(6));
        retention.Keep(pharmacy, 5);
        time.SetUtcNow(Issued.AddYears(7));

        var result = await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        (result is Unit).ShouldBeTrue();
        certificates.Stored.ShouldBeEmpty();
        blobs.Deleted.ShouldBe([CertificateDocuments.NameFor(retained.Id)]);
        journal.IndexOf("commit").ShouldBeGreaterThan(
            journal.IndexOf($"delete:{CertificateDocuments.NameFor(retained.Id).Value}"),
            "the row goes only after its PDF");
    }

    /// <summary>A certificate whose PDF is still pending has its derived name deleted all the same: a render in flight may write it.</summary>
    [Fact]
    public async Task A_certificate_without_a_stored_pdf_has_its_derived_name_deleted_too()
    {
        Member(person, pharmacy, MembershipStart);
        var pending = Stored(Issue(person, Issued), withDocument: false);
        erased.Tombstone(person, Issued.AddYears(4));
        time.SetUtcNow(Issued.AddYears(7));

        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        certificates.Stored.ShouldBeEmpty();
        blobs.Deleted.ShouldBe([CertificateDocuments.NameFor(pending.Id)]);
    }

    /// <summary>
    /// The person was a member of two pharmacies when it was issued: one keeps five years, the other ten. Seven years on,
    /// the second still has it in its view, so it stays; ten years on, neither has, so it goes.
    /// </summary>
    [Theory]
    [InlineData(7, true)]
    [InlineData(10, false)]
    public async Task A_certificate_covered_in_two_pharmacies_stays_while_the_longer_period_keeps_it(
        int yearsLater,
        bool isKept)
    {
        retention.Keep(pharmacy, 5);
        retention.Keep(otherPharmacy, 10);
        Member(person, pharmacy, MembershipStart);
        Member(person, otherPharmacy, MembershipStart);
        var certificate = Stored(Issue(person, Issued));
        erased.Tombstone(person, Issued.AddYears(6));
        time.SetUtcNow(Issued.AddYears(yearsLater));

        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        if (isKept)
        {
            certificates.Stored.ShouldHaveSingleItem().ShouldBeSameAs(certificate);
            blobs.Deleted.ShouldBeEmpty();
        }
        else
        {
            certificates.Stored.ShouldBeEmpty();
            blobs.Deleted.ShouldBe([CertificateDocuments.NameFor(certificate.Id)]);
        }
    }

    /// <summary>A pharmacy that chose no period keeps certificates the default five years (docs/adr/0034, 0039).</summary>
    [Theory]
    [InlineData(4, true)]
    [InlineData(6, false)]
    public async Task The_default_period_applies_where_the_covering_pharmacy_chose_none(
        int yearsLater,
        bool isKept)
    {
        Member(person, pharmacy, MembershipStart);
        Stored(Issue(person, Issued));
        erased.Tombstone(person, Issued.AddYears(3));
        time.SetUtcNow(Issued.AddYears(yearsLater));

        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        certificates.Stored.Count.ShouldBe(isKept ? 1 : 0);
        blobs.Deleted.Count.ShouldBe(isKept ? 0 : 1);
    }

    /// <summary>
    /// The colleague was never erased: their certificate, as old as the erased person's and in the same pharmacy, is not
    /// the purge's to delete; only the tombstoned person's goes.
    /// </summary>
    [Fact]
    public async Task Only_the_certificates_of_erased_persons_are_touched()
    {
        Member(person, pharmacy, MembershipStart);
        Member(otherPerson, pharmacy, MembershipStart);
        var erasedPersons = Stored(Issue(person, Issued));
        var colleagues = Stored(Issue(otherPerson, Issued));
        erased.Tombstone(person, Issued.AddYears(4));
        time.SetUtcNow(Issued.AddYears(7));

        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        certificates.Stored.ShouldHaveSingleItem().ShouldBeSameAs(colleagues);
        blobs.Deleted.ShouldBe([CertificateDocuments.NameFor(erasedPersons.Id)]);
    }

    /// <summary>
    /// Two erased persons hold certificates: the first's no pharmacy keeps, the second's a ten-year pharmacy still does.
    /// Each is held before anything of theirs is read and committed before the next is held, the second too, though
    /// nothing of theirs goes: the commit also ends the hold's transaction.
    /// </summary>
    [Fact]
    public async Task Each_erased_holder_is_held_before_anything_of_theirs_is_read_and_committed_on_their_own()
    {
        retention.Keep(otherPharmacy, 10);
        Member(person, pharmacy, MembershipStart);
        Member(otherPerson, otherPharmacy, MembershipStart);
        Stored(Issue(person, Issued));
        var kept = Stored(Issue(otherPerson, Issued));
        erased.Tombstone(person, Issued.AddYears(4));
        erased.Tombstone(otherPerson, Issued.AddYears(4));
        time.SetUtcNow(Issued.AddYears(7));

        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        var passes = PassesIn(journal);
        passes.Count.ShouldBe(2, string.Join(", ", journal));
        foreach (var pass in passes)
        {
            pass[0].ShouldBe(
                "hold",
                "a membership, passed test or render running at the same time must not slip in between the reads and the deletes");
            pass.ShouldContain("read-certificates");
            pass.ShouldContain("read-memberships");
            pass[^1].ShouldBe("commit");
        }

        unitOfWork.Commits.ShouldBe(2);
        certificates.Stored.ShouldHaveSingleItem().ShouldBeSameAs(kept);
    }

    /// <summary>
    /// #446 review: a person whose purge keeps failing (here a PDF the storage refuses to delete) must not hold up the
    /// purge of everyone after them in id order. Their work is abandoned, rolled back with their hold, and logged (never by
    /// their id, #880); the next person is purged in a transaction of their own, and the next pass tries the failed one again.
    /// </summary>
    [Fact]
    public async Task A_person_whose_purge_fails_is_abandoned_and_logged_and_the_persons_after_them_are_still_purged()
    {
        var (first, second) = person.Value.CompareTo(otherPerson.Value) < 0 ? (person, otherPerson) : (otherPerson, person);
        Member(first, pharmacy, MembershipStart);
        Member(second, otherPharmacy, MembershipStart);
        var stuck = Stored(Issue(first, Issued));
        var purged = Stored(Issue(second, Issued));
        erased.Tombstone(first, Issued.AddYears(4));
        erased.Tombstone(second, Issued.AddYears(4));
        blobs.Failing.Add(CertificateDocuments.NameFor(stuck.Id));
        time.SetUtcNow(Issued.AddYears(7));

        var result = await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        (result is Unit).ShouldBeTrue();
        certificates.Stored.ShouldHaveSingleItem().ShouldBeSameAs(
            stuck,
            "the failed person's certificate stays for the next pass");
        blobs.Deleted.ShouldBe([CertificateDocuments.NameFor(purged.Id)]);
        unitOfWork.Commits.ShouldBe(1);
        journal.Count(entry => entry == "abandon").ShouldBe(1, string.Join(", ", journal));
        var failedDelete = journal.IndexOf($"failed-delete:{CertificateDocuments.NameFor(stuck.Id).Value}");
        var abandon = journal.IndexOf("abandon");
        failedDelete.ShouldBeGreaterThanOrEqualTo(0);
        abandon.ShouldBeGreaterThan(failedDelete, "the failed person is abandoned after their failure");
        abandon.ShouldBeLessThan(
            journal.LastIndexOf("hold"),
            "and before the next person is held, whose hold would otherwise run in their transaction");
        logger.Collector.GetSnapshot().ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Error);
    }

    /// <summary>
    /// #880, the owner's decision of 28 December 2026 (option A): a failed purge is logged as an error naming the
    /// certificates it was handling, never the erased person, as Organisation's sweep logs how many rows it removed, never
    /// whose (docs/adr/0036). The failure's text may name the person, so the entry carries the exception's type, not the
    /// exception. The pass goes on with the next person.
    /// </summary>
    [Fact]
    public async Task A_failed_purge_is_logged_by_its_certificates_and_never_by_the_erased_person()
    {
        var (first, second) = person.Value.CompareTo(otherPerson.Value) < 0 ? (person, otherPerson) : (otherPerson, person);
        Member(first, pharmacy, MembershipStart);
        Member(second, otherPharmacy, MembershipStart);
        var stuck = Stored(Issue(first, Issued));
        var purged = Stored(Issue(second, Issued));
        erased.Tombstone(first, Issued.AddYears(4));
        erased.Tombstone(second, Issued.AddYears(4));
        blobs.Failing.Add(CertificateDocuments.NameFor(stuck.Id));
        blobs.FailureDetail = $" It belongs to person {first.Value}.";
        time.SetUtcNow(Issued.AddYears(7));

        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        var logged = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        logged.Level.ShouldBe(LogLevel.Error);
        logged.Message.ShouldContain(stuck.Id.Value.ToString());
        logged.Message.ShouldContain(nameof(InvalidOperationException));
        var entries = logged.StructuredState.ShouldNotBeNull().Select(entry => $"{entry.Key}={entry.Value}");
        var state = string.Join(" ", entries);
        var exception = logged.Exception?.ToString() ?? string.Empty;
        string[] personForms = [first.Value.ToString(), first.Value.ToString("N")];
        foreach (var form in personForms)
        {
            logged.Message.ShouldNotContain(form, Case.Insensitive);
            state.ShouldNotContain(form, Case.Insensitive);
            exception.ShouldNotContain(form, Case.Insensitive);
        }

        state.ShouldContain(stuck.Id.Value.ToString());
        certificates.Stored.ShouldHaveSingleItem().ShouldBeSameAs(stuck);
        blobs.Deleted.ShouldBe([CertificateDocuments.NameFor(purged.Id)], "the pass goes on with the next person");
    }

    /// <summary>
    /// The person abandoned in one pass is tried again in the next: once the storage deletes their PDF, their certificate
    /// goes too. Their first certificate's PDF, deleted before the second one failed, is deleted again, a missing blob
    /// being success.
    /// </summary>
    [Fact]
    public async Task A_person_abandoned_in_one_pass_is_purged_in_the_next_once_the_failure_is_gone()
    {
        Member(person, pharmacy, MembershipStart);
        var deletedFirst = Stored(Issue(person, Issued));
        var refused = Stored(Issue(person, Issued.AddDays(1)));
        erased.Tombstone(person, Issued.AddYears(4));
        blobs.Failing.Add(CertificateDocuments.NameFor(refused.Id));
        time.SetUtcNow(Issued.AddYears(7));
        await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);
        certificates.Stored.Count.ShouldBe(2, "an abandoned person keeps every certificate until a pass gets through");

        blobs.Failing.Clear();
        var result = await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        (result is Unit).ShouldBeTrue();
        certificates.Stored.ShouldBeEmpty();
        blobs.Deleted.Count(name => name == CertificateDocuments.NameFor(deletedFirst.Id)).ShouldBe(2);
        blobs.Deleted.ShouldContain(CertificateDocuments.NameFor(refused.Id));
    }

    /// <summary>
    /// #462: the purge commits once per holder in one message scope, and Wolverine flushes a scope's outbox once, logging a
    /// warning for every commit after the first. Each holder's commit is therefore one of several
    /// (<c>CommitOneOfSeveralAsync</c>, as Editorial's republish commits, ADR 0019), and none is a plain commit.
    /// </summary>
    [Fact]
    public async Task The_purge_commits_each_holder_as_one_of_several()
    {
        Member(person, pharmacy, MembershipStart);
        Member(otherPerson, otherPharmacy, MembershipStart);
        Stored(Issue(person, Issued));
        Stored(Issue(otherPerson, Issued));
        erased.Tombstone(person, Issued.AddYears(4));
        erased.Tombstone(otherPerson, Issued.AddYears(4));
        time.SetUtcNow(Issued.AddYears(7));

        var result = await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        (result is Unit).ShouldBeTrue();
        unitOfWork.CommitMethods.ShouldBe([nameof(ErasureUnitOfWork.CommitOneOfSeveralAsync), nameof(ErasureUnitOfWork.CommitOneOfSeveralAsync)]);
        unitOfWork.CommitMethods.ShouldNotContain(nameof(ErasureUnitOfWork.CommitAsync));
        certificates.Stored.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_pass_with_nothing_to_purge_succeeds_and_changes_nothing()
    {
        Member(otherPerson, pharmacy, MembershipStart);
        var colleagues = Stored(Issue(otherPerson, Issued));
        erased.Tombstone(person, Issued.AddYears(4));
        time.SetUtcNow(Issued.AddYears(7));

        var result = await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        (result is Unit).ShouldBeTrue();
        unitOfWork.Commits.ShouldBe(0);
        journal.ShouldNotContain("hold");
        blobs.Deleted.ShouldBeEmpty();
        certificates.Stored.ShouldHaveSingleItem().ShouldBeSameAs(colleagues);
    }

    [Fact]
    public async Task The_purge_publishes_nothing()
    {
        Member(person, pharmacy, MembershipStart);
        Stored(Issue(person, Issued));
        erased.Tombstone(person, Issued.AddYears(4));
        time.SetUtcNow(Issued.AddYears(7));

        var result = await Handler().HandleAsync(new PurgeErasedCertificates(), TestContext.Current.CancellationToken);

        (result is Unit).ShouldBeTrue();
        certificates.Stored.ShouldBeEmpty();
        certificates.Published.ShouldBeEmpty();
    }

    private static Certificate Issue(
        PersonIdentifier holder,
        DateTimeOffset issuedAt) => TestCertificates.Issued(holder, "Hygiene 2027", issuedAt);

    /// <summary>The journal after the read of the erased holders, cut into one list per person, each ending at its commit.</summary>
    private static List<List<string>> PassesIn(List<string> entries)
    {
        entries.ShouldContain("read-holders");
        List<List<string>> passes = [];
        List<string> current = [];
        foreach (var entry in entries.Skip(entries.IndexOf("read-holders") + 1))
        {
            current.Add(entry);
            if (entry == "commit")
            {
                passes.Add(current);
                current = [];
            }
        }

        current.ShouldBeEmpty("nothing is read or deleted after the last commit");
        return passes;
    }

    private PurgeErasedCertificatesHandler Handler() => new(
        erased,
        certificates,
        memberships,
        retention,
        blobs,
        unitOfWork,
        time,
        logger);

    /// <summary>A membership of the person in the pharmacy from the instant on, stored as if committed earlier.</summary>
    private void Member(
        PersonIdentifier of,
        PharmacyIdentifier at,
        DateTimeOffset startedAt) =>
        memberships.Memberships.Add(Membership.Started(
            MembershipIdentifier.From(Guid.CreateVersion7()),
            of,
            at,
            HolderName.From("Anna Berger"),
            MembershipRole.Employee,
            Timestamp.From(startedAt)));

    /// <summary>The certificate stored as if committed earlier, its PDF stored at its derived name or still pending.</summary>
    private Certificate Stored(
        Certificate certificate,
        bool withDocument = true)
    {
        if (withDocument)
        {
            certificate.AttachDocument(DocumentReference.From(CertificateDocuments.NameFor(certificate.Id).Value));
        }

        certificates.Stored.Add(certificate);
        return certificate;
    }
}

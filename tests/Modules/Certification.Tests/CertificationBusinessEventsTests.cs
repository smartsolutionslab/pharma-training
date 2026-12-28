using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests;

/// <summary>
/// What Certification's log tells an operator afterwards: a certificate was issued, an erasure removed and retained so
/// many. Each is one entry at Information, with ids and counts only and never the holder's id, written once its commit
/// is done; a redelivery and a failed commit write none.
/// </summary>
public class CertificationBusinessEventsTests
{
    private static readonly DateTimeOffset MembershipStart = new(2027, 1, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset YoungIssue = new(2032, 3, 1, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OldIssue = new(2027, 3, 1, 10, 0, 0, TimeSpan.Zero);

    private readonly List<string> journal = [];
    private readonly InMemoryCertificateStore certificates = new();
    private readonly InMemoryMembershipStore memberships = new();
    private readonly InMemoryCourseVersionStore courseVersions = new();
    private readonly InMemoryErasedPersonStore erased;
    private readonly FakeLogCollector log = new();
    private readonly PersonIdentifier person = PersonIdentifier.From(Guid.CreateVersion7());
    private readonly Guid course = Guid.CreateVersion7();
    private readonly Guid courseVersion = Guid.CreateVersion7();
    private readonly Guid erasure = Guid.CreateVersion7();

    public CertificationBusinessEventsTests()
    {
        erased = new InMemoryErasedPersonStore(journal);
        memberships.Memberships.Add(Membership.Started(
            MembershipIdentifier.From(Guid.CreateVersion7()),
            person,
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            HolderName.From("Anna Berger"),
            MembershipRole.Employee,
            Timestamp.From(MembershipStart)));
        courseVersions.Versions.Add(CourseVersion.Published(
            CourseVersionIdentifier.From(courseVersion),
            CourseIdentifier.From(course),
            CourseVersionNumber.From(1),
            CourseTitle.From("Hygiene 2027"),
            RecurrenceInterval.From(12)));
    }

    [Fact]
    public async Task An_issued_certificate_is_logged_once()
    {
        var passed = TestPassedEvents.Passed(person.Value, course, courseVersion);

        await PassAsync(passed);
        await PassAsync(passed);

        var entry = OnlyEntry(
            "Certificate {Certificate} is issued for attempt {Attempt} at course version {CourseVersion}.");
        var issued = certificates.Stored.ShouldHaveSingleItem();
        entry.GetStructuredStateValue("Certificate").ShouldBe(issued.Id.Value.ToString());
        entry.GetStructuredStateValue("Attempt").ShouldBe(passed.AttemptId.ToString());
        entry.GetStructuredStateValue("CourseVersion").ShouldBe(courseVersion.ToString());
    }

    [Fact]
    public async Task An_erasure_is_logged_once_with_what_it_removed_and_retained()
    {
        HoldCertificates();

        await EraseAsync();
        await EraseAsync();

        var entry = OnlyEntry("Erasure {Erasure} removed {Removed} certificates and retained {Retained}.");
        entry.GetStructuredStateValue("Erasure").ShouldBe(erasure.ToString());
        entry.GetStructuredStateValue("Removed").ShouldBe("1");
        entry.GetStructuredStateValue("Retained").ShouldBe("2");
    }

    [Fact]
    public async Task Nothing_is_logged_when_the_commit_fails()
    {
        var failing = Substitute.For<ICertificationUnitOfWork>();
        failing.CommitAsync(Arg.Any<CancellationToken>()).Returns(Task.FromException(new TimeoutException()));

        await Should.ThrowAsync<TimeoutException>(() => PassAsync(
            TestPassedEvents.Passed(person.Value, course, courseVersion),
            failing));
        await Should.ThrowAsync<TimeoutException>(() => EraseAsync(failing));

        log.GetSnapshot().ShouldBeEmpty();
    }

    [Fact]
    public async Task No_entry_holds_the_persons_id()
    {
        await PassAsync(TestPassedEvents.Passed(person.Value, course, courseVersion));
        await EraseAsync();

        var entries = log.GetSnapshot();
        entries.Count.ShouldBe(2);
        foreach (var entry in entries)
        {
            entry.Message.ShouldNotContain(person.Value.ToString());
            entry.StructuredState.ShouldNotBeNull().ShouldAllBe(value => value.Value != person.Value.ToString());
        }
    }

    private Task PassAsync(
        TestPassedV1 passed,
        ICertificationUnitOfWork? unitOfWork = null) =>
        new TestPassedV1Consumer(
            certificates,
            memberships,
            courseVersions,
            erased,
            unitOfWork ?? certificates,
            new FakeLogger<TestPassedV1Consumer>(log)).HandleAsync(passed, TestContext.Current.CancellationToken);

    private Task EraseAsync(ICertificationUnitOfWork? unitOfWork = null) =>
        new PersonErasureRequestedV1Consumer(
            certificates,
            memberships,
            new InMemoryPharmacyRetentionStore(),
            erased,
            new RecordingBlobDeletes(journal),
            Substitute.For<IPersonalMessagePurge>(),
            unitOfWork ?? new ErasureUnitOfWork(certificates, memberships, erased, journal),
            new FakeTimeProvider(YoungIssue.AddDays(1)),
            new FakeLogger<PersonErasureRequestedV1Consumer>(log)).HandleAsync(
            new PersonErasureRequestedV1(erasure, person.Value),
            TestContext.Current.CancellationToken);

    /// <summary>One certificate no pharmacy keeps any longer, and two the person's pharmacy still does.</summary>
    private void HoldCertificates()
    {
        foreach (var issuedAt in new[] { OldIssue, YoungIssue, YoungIssue })
        {
            certificates.Stored.Add(TestCertificates.Issued(person, "Hygiene 2027", issuedAt));
        }
    }

    private FakeLogRecord OnlyEntry(string template)
    {
        var entry = log.GetSnapshot().ShouldHaveSingleItem();
        entry.Level.ShouldBe(LogLevel.Information);
        entry.GetStructuredStateValue("{OriginalFormat}").ShouldBe(template);
        return entry;
    }
}

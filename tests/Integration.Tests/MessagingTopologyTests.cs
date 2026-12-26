using Aspire.Hosting;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What the AppHost derives for each module from its Application and the contracts, without a list of modules (#183): the
/// exchanges of the events its consumers take (C) and of the integration events of its own contract namespace (P), each
/// named after the event's full CLR name as Wolverine names the exchange. An event a module both publishes and consumes is
/// local to its host and never on the broker (docs/adr/0004), so it is in neither.
/// </summary>
[Trait("Module", "All")]
public class MessagingTopologyTests
{
    private const string Contracts = "SmartSolutionsLab.PharmaTraining.Contracts.";

    private const string ChapterFilesReleased = Contracts + "Editorial.ChapterFilesReleasedV1";

    private const string CourseThumbnailReleased = Contracts + "Editorial.CourseThumbnailReleasedV1";

    private const string CourseVersionPublished = Contracts + "Editorial.CourseVersionPublishedV1";

    private const string CourseVersionPublishedV2 = Contracts + "Editorial.CourseVersionPublishedV2";

    private const string CourseVersionPublishedV3 = Contracts + "Editorial.CourseVersionPublishedV3";

    private const string CourseVersionRetired = Contracts + "Editorial.CourseVersionRetiredV1";

    private const string TestDefinitionPublished = Contracts + "Editorial.TestDefinitionPublishedV1";

    private const string TestDefinitionPublishedV2 = Contracts + "Editorial.TestDefinitionPublishedV2";

    private const string InvitationMailRequested = Contracts + "Organisation.InvitationMailRequestedV1";

    private const string PersonErasureRequested = Contracts + "Organisation.PersonErasureRequestedV1";

    private const string ComplianceErasureCompleted = Contracts + "Compliance.ComplianceErasureCompletedV1";

    private const string CertificationErasureCompleted = Contracts + "Certification.CertificationErasureCompletedV1";

    private const string EditorialErasureCompleted = Contracts + "Editorial.EditorialErasureCompletedV1";

    private const string LearningErasureCompleted = Contracts + "Learning.LearningErasureCompletedV1";

    private const string ContentCompleted = Contracts + "Learning.ContentCompletedV1";

    private const string LearningSessionStarted = Contracts + "Learning.LearningSessionStartedV1";

    private const string CatalogContentRequested = Contracts + "Catalog.CatalogCourseVersionContentRequestedV1";

    private const string LearningContentRequested = Contracts + "Learning.LearningCourseVersionContentRequestedV1";

    private const string AssessmentTestDefinitionRequested = Contracts + "Assessment.AssessmentTestDefinitionRequestedV1";

    /// <summary>
    /// #509: Catalog copies the released thumbnail. #547: it takes the published version from V3, no longer from V2, and
    /// asks Editorial for its content again when the claim check expired (docs/adr/0054).
    /// </summary>
    [Fact]
    public void Catalog_consumes_the_thumbnail_release_v3_of_the_published_version_and_its_retirement_and_publishes_its_content_request()
    {
        var (consumed, published) = MessagingTopology.Of("catalog");

        consumed.ShouldBe(
            [CourseThumbnailReleased, CourseVersionPublishedV3, CourseVersionRetired],
            ignoreOrder: false);
        consumed.ShouldNotContain(CourseVersionPublished);
        consumed.ShouldNotContain(CourseVersionPublishedV2);
        published.ShouldBe([CatalogContentRequested], ignoreOrder: false);
    }

    /// <summary>#115: Organisation announces the erasure to every service and records Certification's, Compliance's, Editorial's and Learning's completions as steps.</summary>
    [Fact]
    public void Organisation_publishes_its_membership_pharmacy_and_erasure_events_consumes_every_erasure_completion_and_leaves_its_local_mail_requests_off_the_broker()
    {
        var (consumed, published) = MessagingTopology.Of("organisation");

        consumed.ShouldNotContain(InvitationMailRequested);
        consumed.ShouldBe(
            [CertificationErasureCompleted, ComplianceErasureCompleted, EditorialErasureCompleted, LearningErasureCompleted],
            ignoreOrder: false);
        published.ShouldNotContain(InvitationMailRequested);
        consumed.ShouldNotContain(Contracts + "Organisation.ErasureConfirmationMailRequestedV1");
        published.ShouldNotContain(Contracts + "Organisation.ErasureConfirmationMailRequestedV1");
        consumed.ShouldNotContain(
            Contracts + "Organisation.AccountDeletionRequestedV1",
            "#115 slice 6: the account's deletion is Organisation's own work item");
        published.ShouldNotContain(
            Contracts + "Organisation.AccountDeletionRequestedV1",
            "#115 slice 6: the account's deletion is Organisation's own work item");
        consumed.ShouldNotContain(
            Contracts + "Organisation.ErasureAlertMailRequestedV1",
            "#514: the owner's alert is Organisation's own work item");
        published.ShouldNotContain(
            Contracts + "Organisation.ErasureAlertMailRequestedV1",
            "#514: the owner's alert is Organisation's own work item");
        published.ShouldBe(
            [Contracts + "Organisation.MembershipChangedV1", Contracts + "Organisation.MembershipEndedV1", Contracts + "Organisation.MembershipStartedV1", PersonErasureRequested, Contracts + "Organisation.PharmacyRegisteredV1"],
            ignoreOrder: false);
    }

    /// <summary>
    /// #115: Editorial consumes the erasure request, its only event from another module, and announces its completion.
    /// #503: it announces a published version in V2 beside V1, and releases its thumbnail, so its user may publish to both
    /// exchanges, and it alone (ADR 0011 D5). #547: and in V3, whose content travels by claim check (docs/adr/0054), and it
    /// releases a version again when Catalog or Learning asks for its content, or Assessment for its test definition; its test
    /// goes out as test definition V2 too, whose questions travel by claim check.
    /// </summary>
    [Fact]
    public void Editorial_publishes_the_test_definition_the_released_files_and_its_erasure_completion_beside_the_course_versions_and_consumes_the_erasure_request_and_the_content_requests()
    {
        var (consumed, published) = MessagingTopology.Of("editorial");

        consumed.ShouldBe(
            [AssessmentTestDefinitionRequested, CatalogContentRequested, LearningContentRequested, PersonErasureRequested],
            ignoreOrder: false);
        published.ShouldBe(
            [ChapterFilesReleased, CourseThumbnailReleased, CourseVersionPublished, CourseVersionPublishedV2, CourseVersionPublishedV3, CourseVersionRetired, EditorialErasureCompleted, TestDefinitionPublished, TestDefinitionPublishedV2],
            ignoreOrder: false);
    }

    /// <summary>
    /// #616 (D5): Editorial's request to index a course is its own work item, which it both publishes and consumes, so it
    /// stays on the host's durable local queue (docs/adr/0026) and has no topic: it is in neither list.
    /// </summary>
    [Fact]
    public void Editorial_keeps_its_course_content_index_requests_off_the_broker()
    {
        const string indexRequested = Contracts + "Editorial." + nameof(CourseContentIndexRequestedV1);
        var (consumed, published) = MessagingTopology.Of("editorial");

        consumed.ShouldNotContain(indexRequested);
        published.ShouldNotContain(indexRequested);
    }

    /// <summary>
    /// #547: Assessment takes the published test from test definition V2, no longer from V1, and asks Editorial for its
    /// test definition again when the claim check expired (docs/adr/0054); it publishes its attempts' outcomes as before.
    /// </summary>
    [Fact]
    public void Assessment_consumes_test_definition_v2_and_the_content_completions_and_publishes_its_test_definition_request_beside_the_outcomes()
    {
        var (consumed, published) = MessagingTopology.Of("assessment");

        consumed.ShouldNotContain(TestDefinitionPublished);
        consumed.ShouldBe([TestDefinitionPublishedV2, ContentCompleted], ignoreOrder: false);
        published.ShouldBe(
            [AssessmentTestDefinitionRequested, Contracts + "Assessment.AttemptsExhaustedV1", Contracts + "Assessment.TestFailedV1", Contracts + "Assessment.TestPassedV1"],
            ignoreOrder: false);
    }

    /// <summary>
    /// #509: Compliance takes the published version from V2, no longer from V1, and copies the released thumbnail. #547:
    /// it takes it from V3, no longer from V2 (docs/adr/0054).
    /// </summary>
    [Fact]
    public void Compliance_consumes_the_course_versions_the_memberships_the_learning_progress_and_the_certificates()
    {
        var (consumed, _) = MessagingTopology.Of("compliance");

        consumed.ShouldNotContain(CourseVersionPublished);
        consumed.ShouldNotContain(CourseVersionPublishedV2);
        consumed.ShouldBe(
            [Contracts + "Assessment.AttemptsExhaustedV1", Contracts + "Certification.CertificateIssuedV1", CourseThumbnailReleased, CourseVersionPublishedV3, CourseVersionRetired, Contracts + "Learning.ContentCompletedV1", Contracts + "Learning.LearningSessionStartedV1", Contracts + "Organisation.MembershipChangedV1", Contracts + "Organisation.MembershipEndedV1", Contracts + "Organisation.MembershipStartedV1", PersonErasureRequested],
            ignoreOrder: false);
    }

    /// <summary>#115: Compliance erases a person on Organisation's request and announces its completion to Organisation.</summary>
    [Fact]
    public void Compliance_consumes_the_erasure_request_and_publishes_its_erasure_completion()
    {
        var (consumed, published) = MessagingTopology.Of("compliance");

        consumed.ShouldContain(PersonErasureRequested);
        published.ShouldContain(ComplianceErasureCompleted);
    }

    /// <summary>#547: Certification takes the published version from V3, no longer from V1 (docs/adr/0054).</summary>
    [Fact]
    public void Certification_consumes_the_published_course_version_from_v3_only()
    {
        var (consumed, _) = MessagingTopology.Of("certification");

        consumed.ShouldNotContain(CourseVersionPublished);
        consumed.ShouldNotContain(CourseVersionPublishedV2);
        consumed.ShouldContain(CourseVersionPublishedV3);
    }

    /// <summary>
    /// #115 (slice 4): Certification erases a person on Organisation's request and announces its completion to
    /// Organisation; its document requests stay local to its host.
    /// </summary>
    [Fact]
    public void Certification_consumes_the_erasure_request_and_publishes_its_erasure_completion()
    {
        var (consumed, published) = MessagingTopology.Of("certification");

        consumed.ShouldContain(PersonErasureRequested);
        published.ShouldContain(CertificationErasureCompleted);
        published.ShouldNotContain(Contracts + "Certification.CertificateDocumentRequestedV1");
    }

    /// <summary>
    /// #41: Learning copies the files Editorial releases, so its queue is bound to their exchange too; #194: it keeps a
    /// copy of the memberships, so it is bound to Organisation's three membership exchanges; #195: it keeps the
    /// retirements, so it is bound to the retirement's exchange; #42: it reopens or finishes a session on Assessment's
    /// test outcomes, so it is bound to their two exchanges. #547: it takes the published version from V3, no longer from
    /// V1, and asks Editorial for its content again when the claim check expired (docs/adr/0054).
    /// </summary>
    [Fact]
    public void Learning_consumes_the_course_versions_the_released_files_and_the_memberships_and_publishes_its_session_events_and_its_content_request()
    {
        var (consumed, published) = MessagingTopology.Of("learning");

        consumed.ShouldBe(
            [Contracts + "Assessment.AttemptsExhaustedV1", Contracts + "Assessment.TestPassedV1", ChapterFilesReleased, CourseVersionPublishedV3, CourseVersionRetired, Contracts + "Organisation.MembershipChangedV1", Contracts + "Organisation.MembershipEndedV1", Contracts + "Organisation.MembershipStartedV1", PersonErasureRequested],
            ignoreOrder: false);
        published.ShouldBe(
            [Contracts + "Learning.ContentCompletedV1", LearningContentRequested, LearningErasureCompleted, Contracts + "Learning.LearningSessionStartedV1"],
            ignoreOrder: false);
    }

    /// <summary>#42: Learning reopens the failed chapters on the exhaustion and finishes the session on the passed test.</summary>
    [Fact]
    public void Learning_consumes_the_test_outcomes()
    {
        var (consumed, _) = MessagingTopology.Of("learning");

        consumed.ShouldContain(Contracts + "Assessment.AttemptsExhaustedV1");
        consumed.ShouldContain(Contracts + "Assessment.TestPassedV1");
    }

    [Fact]
    public void Learning_consumes_the_two_course_version_exchanges_and_publishes_its_session_events()
    {
        var (consumed, published) = MessagingTopology.Of("learning");

        consumed.ShouldContain(CourseVersionPublishedV3);
        consumed.ShouldNotContain(CourseVersionPublished);
        consumed.ShouldContain(CourseVersionRetired);
        published.ShouldBe(
            [ContentCompleted, LearningContentRequested, LearningErasureCompleted, LearningSessionStarted],
            ignoreOrder: false);
    }

    [Fact]
    public void The_module_is_matched_ignoring_case()
    {
        MessagingTopology.Of("Catalog").Consumed.ShouldBe(
            [CourseThumbnailReleased, CourseVersionPublishedV3, CourseVersionRetired],
            ignoreOrder: false);
    }

    [Fact]
    public void A_module_without_an_application_fails_naming_it_and_how_the_apphost_finds_one()
    {
        var failure = Should.Throw<InvalidOperationException>(() => MessagingTopology.Of("nowhere"));

        failure.Message.ShouldContain("nowhere");
        failure.Message.ShouldContain("*.Application");
    }

    [Fact]
    public void A_consumer_that_takes_a_service_of_another_assembly_beside_its_event_is_read_by_its_event_alone()
    {
        // AGENTS.md lets a consumer take dependencies as extra Handle parameters (IDispatcher, ILogger<T>,
        // Wolverine.IMessageContext); their assemblies are not among those the AppHost reads.
        using var probe = ConsumerProbe.Compile("Probe", """
            using Probe.Dependency;
            using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

            namespace SmartSolutionsLab.PharmaTraining.Modules.Probe.Application;

            public sealed class CourseVersionPublishedConsumer
            {
                public void Handle(CourseVersionPublishedV1 message, IMessageContext context)
                {
                }
            }
            """);

        var (consumed, published) = MessagingTopology.Of("probe", [probe.Application, probe.Contracts]);

        consumed.ShouldBe([CourseVersionPublished], ignoreOrder: false);
        published.ShouldBeEmpty();
    }

    [Fact]
    public void A_handler_method_whose_message_is_no_contract_grants_no_exchange()
    {
        // A helper named like a handler, or a typo in one, must not widen what the service's broker user may read.
        using var probe = ConsumerProbe.Compile("Probe", """
            using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

            namespace SmartSolutionsLab.PharmaTraining.Modules.Probe.Application;

            public sealed class CourseVersionPublishedConsumer
            {
                public void Handle(CourseVersionPublishedV1 message)
                {
                }

                public static void Handle(string note)
                {
                }
            }
            """);

        var (consumed, _) = MessagingTopology.Of("probe", [probe.Application, probe.Contracts]);

        consumed.ShouldBe([CourseVersionPublished], ignoreOrder: false);
    }

    [Fact]
    public async Task Every_service_host_publishes_only_its_own_modules_events_and_consumes_none_of_them()
    {
        await using var builder = await PublishedAppHost.ModelAsync(
            PublishedAppHost.Staging,
            TestContext.Current.CancellationToken);
        var services = PublishedAppHost.Services(builder);

        services.ShouldNotBeEmpty();
        List<string> everyPublished = [];
        List<string> everyConsumed = [];
        foreach (var service in services)
        {
            var (consumed, published) = MessagingTopology.Of(service.Name);
            everyPublished.AddRange(published);
            everyConsumed.AddRange(consumed);
            var own = $"{Contracts}{service.Name}.";

            published.ShouldAllBe(
                exchange => exchange.StartsWith(own, StringComparison.OrdinalIgnoreCase),
                $"{service.Name} would be granted another module's exchanges.");
            consumed.ShouldAllBe(
                exchange => !exchange.StartsWith(own, StringComparison.OrdinalIgnoreCase),
                $"{service.Name} consumes an event of its own module from the broker; it is local.");
            consumed.ShouldBe(
                [.. consumed.Order(StringComparer.Ordinal)],
                ignoreOrder: false,
                $"{service.Name}'s consumed exchanges are not sorted ordinally.");
            published.ShouldBe(
                [.. published.Order(StringComparer.Ordinal)],
                ignoreOrder: false,
                $"{service.Name}'s published exchanges are not sorted ordinally.");
        }

        everyPublished.ShouldNotBeEmpty("no service publishes anything on the broker");
        everyPublished.ShouldBeUnique("two services would be granted the same event's exchange");
        everyConsumed.ShouldAllBe(
            exchange => everyPublished.Contains(exchange),
            "a service consumes an event no service publishes");
    }
}

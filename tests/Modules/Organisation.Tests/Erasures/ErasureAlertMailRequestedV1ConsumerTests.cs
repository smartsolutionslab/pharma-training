using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using NSubstitute.ExceptionExtensions;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// A burst of erasures by one support account (#514, owner decision 3) is always logged at Warning, naming the account,
/// the count, the window and the latest erasure, and mailed to the owner's address where one is set. Without an address
/// it is logged only. An address the server refuses for good is given up and logged as an error; any other failed send
/// is rethrown, so Wolverine retries it.
/// </summary>
public class ErasureAlertMailRequestedV1ConsumerTests
{
    private static readonly EmailAddress OwnerAddress = EmailAddress.From("alerts@example.com");
    private static readonly DateTimeOffset RequestedAt = new(2027, 5, 3, 10, 0, 0, TimeSpan.Zero);

    private readonly IMailSender mails = Substitute.For<IMailSender>();
    private readonly FakeLogger<ErasureAlertMailRequestedV1Consumer> logger = new();
    private readonly List<OutgoingMail> sent = [];
    private readonly ErasureAlertMailRequestedV1 alert = new(
        Guid.CreateVersion7(),
        Guid.CreateVersion7(),
        RequestedAt,
        6,
        TimeSpan.FromHours(1));

    public ErasureAlertMailRequestedV1ConsumerTests()
    {
        mails.SendAsync(Arg.Do<OutgoingMail>(sent.Add), Arg.Any<CancellationToken>()).Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task The_alert_is_logged_at_warning_with_the_actor_the_count_and_the_erasure()
    {
        await Consumer(OwnerAddress).HandleAsync(alert, TestContext.Current.CancellationToken);

        var warning = logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.Message.ShouldContain(alert.RequestedBy.ToString());
        warning.Message.ShouldContain("6");
        warning.Message.ShouldContain(alert.ErasureId.ToString());
        warning.Message.ShouldContain(TimeSpan.FromHours(1).ToString());
    }

    [Fact]
    public async Task The_alert_is_mailed_to_the_owner_address()
    {
        await Consumer(OwnerAddress).HandleAsync(alert, TestContext.Current.CancellationToken);

        var mail = sent.ShouldHaveSingleItem();
        mail.ShouldBe(ErasureAlertMails.Compose(OwnerAddress, alert));
        mail.To.ShouldBe("alerts@example.com");
        mail.Subject.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Without_an_owner_address_the_alert_is_logged_only()
    {
        await Consumer(null).HandleAsync(alert, TestContext.Current.CancellationToken);

        await mails.DidNotReceiveWithAnyArgs().SendAsync(default!, TestContext.Current.CancellationToken);
        var logged = logger.Collector.GetSnapshot();
        logged.Count.ShouldBe(2, "the alert and the missing address are each logged");
        logged.ShouldAllBe(record => record.Level == LogLevel.Warning);
        logged[1].Message.ShouldContain("Mail:OwnerAddress");
    }

    [Fact]
    public async Task The_missing_owner_address_is_logged_with_the_erasure_and_without_the_support_account()
    {
        await Consumer(null).HandleAsync(alert, TestContext.Current.CancellationToken);

        var missing = logger.Collector.GetSnapshot()
            .Where(record => record.Message.Contains("Mail:OwnerAddress", StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        missing.GetStructuredStateValue("Erasure").ShouldBe(alert.ErasureId.ToString());
        missing.Message.ShouldContain(alert.ErasureId.ToString());
        missing.Message.ShouldNotContain(alert.RequestedBy.ToString());
        missing.StructuredState.ShouldNotBeNull().ShouldAllBe(value => value.Value != alert.RequestedBy.ToString());
    }

    [Fact]
    public async Task An_owner_address_the_server_refuses_for_good_is_given_up_and_logged_as_an_error()
    {
        var mailNotSentException = new MailNotSentException(
            "The SMTP server refused the mail at RecipientNotAccepted with 550 MailboxUnavailable.",
            mayHaveBeenDelivered: false,
            recipientRefused: true);
        mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(mailNotSentException);

        await Consumer(OwnerAddress).HandleAsync(alert, TestContext.Current.CancellationToken);

        var error = logger.Collector.GetSnapshot().Where(record => record.Level == LogLevel.Error).ShouldHaveSingleItem();
        error.Message.ShouldContain(alert.ErasureId.ToString());
        error.Message.ShouldNotContain("alerts@example.com");
    }

    [Fact]
    public async Task Any_other_failed_send_is_rethrown_so_it_is_retried()
    {
        var gone = new IOException("The SMTP server is gone.");
        mails.SendAsync(Arg.Any<OutgoingMail>(), Arg.Any<CancellationToken>()).ThrowsAsync(gone);

        var thrown = await Should.ThrowAsync<IOException>(() => Consumer(OwnerAddress).HandleAsync(
            alert,
            TestContext.Current.CancellationToken));

        thrown.ShouldBeSameAs(gone);
    }

    private ErasureAlertMailRequestedV1Consumer Consumer(EmailAddress? owner)
    {
        var erasureAlertSettings = new ErasureAlertSettings
        {
            OwnerAddress = owner,
        };

        return new(erasureAlertSettings, mails, logger);
    }
}

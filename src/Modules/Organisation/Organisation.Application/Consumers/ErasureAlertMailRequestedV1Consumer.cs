using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>
/// Alerts the owner to a burst of erasures by one support account (#514, owner decision 3): always logs a Warning naming
/// the account, the count, the window and the latest erasure, and mails <c>Mail:OwnerAddress</c> where one is set;
/// without one the alert is logged only. An address the server refuses for good is given up and logged as an error by
/// the erasure's id; any other failed send is rethrown, so Wolverine retries and finally dead-letters the message, which
/// holds ids and a count only. It changes no state: a redelivery after a send that returned mails the owner again, the
/// gap ADR 0004 accepts, and a duplicate alert is harmless.
/// </summary>
public sealed partial class ErasureAlertMailRequestedV1Consumer(
    ErasureAlertSettings settings,
    IMailSender mails,
    ILogger<ErasureAlertMailRequestedV1Consumer> logger)
{
    private readonly ErasureAlertSettings settings = settings;
    private readonly IMailSender mails = mails;
    private readonly ILogger<ErasureAlertMailRequestedV1Consumer> logger = logger;

    public async Task HandleAsync(
        ErasureAlertMailRequestedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.ErasureId, nameof(message.ErasureId)).IsNotEmpty();
        Ensure.That(message.RequestedBy, nameof(message.RequestedBy)).IsNotEmpty();

        BurstOfErasures(logger, message.RequestedBy, message.Count, message.Window, message.ErasureId);

        if (!settings.OwnerAddress.HasValue)
        {
            NoOwnerAddress(logger, message.RequestedBy);
            return;
        }

        try
        {
            await mails.SendAsync(ErasureAlertMails.Compose(settings.OwnerAddress.Value, message), cancellationToken);
        }
        catch (MailNotSentException refused) when (refused.RecipientRefused)
        {
            OwnerAddressRefused(logger, message.ErasureId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Support account {Actor} requested {Count} erasures within {Window}; the latest is erasure {Erasure}.")]
    private static partial void BurstOfErasures(
        ILogger logger,
        Guid actor,
        int count,
        TimeSpan window,
        Guid erasure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No owner address is set (Mail:OwnerAddress); the erasure alert for {Actor} is logged only.")]
    private static partial void NoOwnerAddress(
        ILogger logger,
        Guid actor);

    [LoggerMessage(Level = LogLevel.Error, Message = "The mail server refused the owner's address for good; the alert about erasure {Erasure} is not mailed.")]
    private static partial void OwnerAddressRefused(
        ILogger logger,
        Guid erasure);
}

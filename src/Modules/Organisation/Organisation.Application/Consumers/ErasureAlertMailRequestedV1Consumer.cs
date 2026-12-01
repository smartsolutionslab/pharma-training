using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Consumers;

/// <summary>TODO(#514) stub for the red tests: takes the alert and does nothing with it yet.</summary>
public sealed class ErasureAlertMailRequestedV1Consumer(ErasureAlertSettings settings, IMailSender mails, ILogger<ErasureAlertMailRequestedV1Consumer> logger)
{
    private readonly ErasureAlertSettings settings = settings;
    private readonly IMailSender mails = mails;
    private readonly ILogger<ErasureAlertMailRequestedV1Consumer> logger = logger;

    public Task HandleAsync(ErasureAlertMailRequestedV1 message, CancellationToken cancellationToken)
    {
        Ensure.That(message).IsNotNull();
        Ensure.That(settings).IsNotNull();
        Ensure.That(mails).IsNotNull();
        Ensure.That(logger).IsNotNull();
        return Task.CompletedTask;
    }
}

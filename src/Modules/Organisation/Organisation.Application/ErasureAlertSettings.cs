using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>
/// When one support account's erasures alert the owner (#514): more than <see cref="Threshold"/> within
/// <see cref="Window"/>, mailed to <see cref="OwnerAddress"/> where one is set. <see cref="Default"/> is more than 5
/// within an hour, with no address.
/// </summary>
public sealed record ErasureAlertSettings
{
    public const int DefaultThreshold = 5;

    public static readonly TimeSpan DefaultWindow = TimeSpan.FromHours(1);

    public static ErasureAlertSettings Default { get; } = new();

    public int Threshold { get; init; } = DefaultThreshold;

    public TimeSpan Window { get; init; } = DefaultWindow;

    public Option<EmailAddress> OwnerAddress { get; init; } = Option<EmailAddress>.None;
}

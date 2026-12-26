using System.ComponentModel.DataAnnotations;
using System.Globalization;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

/// <summary>
/// When one support account's erasures alert the owner (#514), bound from <c>Organisation:ErasureAlert</c>: beyond
/// <see cref="Threshold"/> within <see cref="Window"/>.
/// </summary>
public sealed class ErasureAlertLimitsSettings
{
    public const string Section = "Organisation:ErasureAlert";

    private const int MostErasures = 10000;

    private static readonly TimeSpan LeastWindow = TimeSpan.FromMinutes(1);

    private static readonly TimeSpan MostWindow = TimeSpan.FromDays(1);

    [Range(
        1,
        MostErasures,
        ErrorMessage = "The setting " + OrganisationLimits.ErasureAlertThresholdKey
            + " accepts a whole number from {1} to {2}, or nothing for the default.")]
    public int Threshold { get; init; } = ErasureAlertSettings.DefaultThreshold;

    /// <summary>
    /// The duration as it is written, <c>hh:mm:ss</c> or <c>d.hh:mm:ss</c>: as a <see cref="TimeSpan"/> the binder would
    /// read <c>1:00</c> as an hour, which <see cref="SettingDuration"/> refuses (#462).
    /// </summary>
    public string Window { get; init; } = ErasureAlertSettings.DefaultWindow.ToString(
        "c",
        CultureInfo.InvariantCulture);

    /// <summary>Whether <see cref="Window"/> is a duration from one minute to one day.</summary>
    public bool HasWindowInRange() =>
        SettingDuration.TryParse(Window, out var window) && window >= LeastWindow && window <= MostWindow;
}

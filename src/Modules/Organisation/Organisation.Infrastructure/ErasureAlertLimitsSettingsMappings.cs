using System.Globalization;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure;

internal static class ErasureAlertLimitsSettingsMappings
{
    extension(ErasureAlertLimitsSettings settings)
    {
        public ErasureAlertSettings ToErasureAlertSettings(string? ownerAddress) => new()
        {
            Threshold = settings.Threshold,
            Window = TimeSpan.Parse(settings.Window, CultureInfo.InvariantCulture),
            OwnerAddress = string.IsNullOrWhiteSpace(ownerAddress) ? null : EmailAddress.From(ownerAddress),
        };
    }
}

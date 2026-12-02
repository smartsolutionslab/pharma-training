namespace SmartSolutionsLab.PharmaTraining.Tests.Fakes;

/// <summary>
/// The connection string of Microsoft's Service Bus emulator, which runs locally and in the integration tests
/// (docs/adr/0053). Its key, <c>SAS_KEY_VALUE</c>, is the emulator's fixed, public placeholder, the same on every machine,
/// not a secret; a deployed namespace has no key at all, and a service refuses a key for anything but the emulator.
/// </summary>
public static class ServiceBusEmulator
{
    /// <summary>The emulator's connection string at <paramref name="endpoint"/>, <c>sb://localhost</c> by default.</summary>
    public static string ConnectionString(string endpoint = "sb://localhost") =>
        $"Endpoint={endpoint};SharedAccessKeyName=RootManageSharedAccessKey;SharedAccessKey=SAS_KEY_VALUE;UseDevelopmentEmulator=true;";
}

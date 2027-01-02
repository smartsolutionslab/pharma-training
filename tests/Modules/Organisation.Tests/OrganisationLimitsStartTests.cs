using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests;

/// <summary>
/// The invitation mail limits and the erasure alert are options checked when the host starts (#706): the module
/// registers whatever the values, a bad one stops the start naming its key, and an absent or blank one is its default.
/// </summary>
public class OrganisationLimitsStartTests
{
    private const string CooldownKey = "Organisation:InvitationLimits:RenewCooldownMinutes";
    private const string CapKey = "Organisation:InvitationLimits:MailsPerPharmacyPerDay";
    private const string RecipientCooldownKey = "Organisation:InvitationLimits:RecipientCooldownMinutes";
    private const string SenderCapKey = "Organisation:InvitationLimits:MailsPerSenderPerDay";
    private const string AlertThresholdKey = "Organisation:ErasureAlert:Threshold";
    private const string AlertWindowKey = "Organisation:ErasureAlert:Window";
    private const string OwnerAddressKey = "Mail:OwnerAddress";

    [Theory]
    [InlineData(CooldownKey, "1441")]
    [InlineData(CapKey, "0")]
    [InlineData(RecipientCooldownKey, "0")]
    [InlineData(SenderCapKey, "10001")]
    [InlineData(AlertThresholdKey, "10001")]
    [InlineData(AlertWindowKey, "1:00")]
    [InlineData(AlertWindowKey, "1.00:00:01")]
    [InlineData(OwnerAddressKey, "not an address")]
    [InlineData(OwnerAddressKey, "alerts")]
    [InlineData(OwnerAddressKey, "Owner <alerts>")]
    public async Task A_value_out_of_range_stops_the_host_as_it_starts_naming_the_key(
        string key,
        string value)
    {
        using var host = HostWith((key, value));

        var stopped = await Should.ThrowAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        stopped.Message.ShouldContain(key);
    }

    [Theory]
    [InlineData(CooldownKey)]
    [InlineData(SenderCapKey)]
    [InlineData(AlertThresholdKey)]
    public async Task A_value_that_is_no_whole_number_stops_the_host_as_it_starts_naming_the_key(string key)
    {
        using var host = HostWith((key, "abc"));

        var stopped = await Should.ThrowAsync<Exception>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        stopped.Message.ShouldContain(key);
    }

    [Fact]
    public async Task Every_bad_value_of_a_section_is_named_at_once()
    {
        using var host = HostWith((CooldownKey, "0"), (SenderCapKey, "0"));

        var stopped = await Should.ThrowAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        stopped.Message.ShouldContain(CooldownKey);
        stopped.Message.ShouldContain(SenderCapKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task An_absent_or_blank_value_starts_the_host_with_the_defaults(string? value)
    {
        using var host = HostWith(
            (CooldownKey, value),
            (CapKey, value),
            (RecipientCooldownKey, value),
            (SenderCapKey, value),
            (AlertThresholdKey, value),
            (AlertWindowKey, value),
            (OwnerAddressKey, value));

        await host.StartAsync(TestContext.Current.CancellationToken);

        host.Services.GetRequiredService<InvitationMailLimits>().ShouldBe(InvitationMailLimits.Default);
        host.Services.GetRequiredService<RecipientAndSenderMailLimits>().ShouldBe(RecipientAndSenderMailLimits.Default);
        host.Services.GetRequiredService<ErasureAlertSettings>().ShouldBe(ErasureAlertSettings.Default);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    private static IHost HostWith(params (string Key, string? Value)[] settings)
    {
        Dictionary<string, string?> values = new() { ["ConnectionStrings:database"] = "Host=localhost" };
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        var hostSettings = new HostApplicationBuilderSettings { EnvironmentName = Environments.Development };
        var builder = Host.CreateEmptyApplicationBuilder(hostSettings);
        builder.Configuration.AddInMemoryCollection(values);
        new OrganisationModule().AddServices(builder.Services, builder.Configuration);
        return builder.Build();
    }
}

using System.Globalization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace SmartSolutionsLab.PharmaTraining.Settings.Tests;

/// <summary>
/// Limits and durations from configuration: bound to a settings class, checked against its data annotations when the host
/// starts, so a host with a missing or wrong value does not start, naming it, rather than failing at its first use.
/// </summary>
public class ValidatedSettingsTests
{
    [Fact]
    public async Task A_host_with_values_in_range_starts_and_reads_them()
    {
        using var host = Host(new() { ["Exports:MaxRows"] = "500", ["Exports:Timeout"] = "00:00:30" });

        await host.StartAsync(TestContext.Current.CancellationToken);

        var limits = host.Services.GetRequiredService<IOptions<ExportLimits>>().Value;
        limits.MaxRows.ShouldBe(500);
        limits.Timeout.ShouldBe(TimeSpan.FromSeconds(30));
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_host_without_the_section_does_not_start_and_names_what_is_missing()
    {
        using var host = Host([]);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "MaxRows").ShouldBeTrue(refused.Message);
        Names(refused.Message, "Timeout").ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task A_duration_out_of_range_stops_the_host_naming_it()
    {
        using var host = Host(new() { ["Exports:MaxRows"] = "500", ["Exports:Timeout"] = "01:00:00" });

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Timeout").ShouldBeTrue(refused.Message);
        Names(refused.Message, "MaxRows").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task A_host_without_the_section_does_not_start_even_when_the_annotations_would_accept_the_defaults()
    {
        using var host = ImportsHost([]);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Imports:MaxRows").ShouldBeTrue(refused.Message);
        Names(refused.Message, "Imports:Timeout").ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task A_host_missing_one_value_does_not_start_and_names_only_that_value()
    {
        using var host = ImportsHost(new() { ["Imports:MaxRows"] = "100" });

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Imports:Timeout").ShouldBeTrue(refused.Message);
        Names(refused.Message, "Imports:MaxRows").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task A_duration_given_only_as_a_child_key_is_missing()
    {
        using var host = ImportsHost(new() { ["Imports:MaxRows"] = "100", ["Imports:Timeout:Unexpected"] = "x" });

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Imports:Timeout").ShouldBeTrue(refused.Message);
        Names(refused.Message, "Imports:MaxRows").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task A_host_with_nested_settings_and_collections_of_settings_starts_and_reads_them()
    {
        using var host = ArchivesHost(Archives());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var archives = host.Services.GetRequiredService<IOptions<ArchiveSettings>>().Value;
        archives.Limits.Retry.Delay.ShouldBe(TimeSpan.FromSeconds(2));
        archives.Targets.Single().Name.ShouldBe("cold");
        archives.Mirrors["eu"].Timeout.ShouldBe(TimeSpan.FromSeconds(45));
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Archives:Limits:Timeout")]
    [InlineData("Archives:Limits:Retry:Delay")]
    [InlineData("Archives:Targets:0:Timeout")]
    [InlineData("Archives:Mirrors:eu:Name")]
    public async Task A_value_missing_inside_nested_settings_stops_the_host_naming_its_path(string missing)
    {
        var settings = Archives();
        settings.Remove(missing);
        using var host = ArchivesHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, missing).ShouldBeTrue(refused.Message);
        Names(refused.Message, "Archives:Limits:MaxRows").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task Settings_the_binder_fills_without_a_setter_are_read_and_those_it_cannot_fill_need_no_value()
    {
        using var host = BatchesHost(Batches());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var batches = host.Services.GetRequiredService<IOptions<BatchSettings>>().Value;
        batches.Retry.Delay.ShouldBe(TimeSpan.FromSeconds(2));
        batches.Backoff.Delay.ShouldBe(TimeSpan.FromSeconds(5));
        batches.Targets.Single().Name.ShouldBe("cold");
        batches.Mirrors["eu"].Name.ShouldBe("eu-west");
        batches.Replicas.Single().Name.ShouldBe("warm");
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Batches:Retry:Delay")]
    [InlineData("Batches:Backoff:Delay")]
    [InlineData("Batches:Targets:0:Timeout")]
    [InlineData("Batches:Mirrors:eu:Timeout")]
    [InlineData("Batches:Replicas:0:Timeout")]
    public async Task A_value_missing_inside_settings_the_binder_fills_without_a_setter_stops_the_host(string missing)
    {
        var settings = Batches();
        settings.Remove(missing);
        using var host = BatchesHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, missing).ShouldBeTrue(refused.Message);
        Names(refused.Message, "Batches:Retry:Attempts").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task A_tree_of_settings_ends_where_its_configuration_ends()
    {
        using var host = TreeHost(Tree());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var tree = host.Services.GetRequiredService<IOptions<SettingsNode>>().Value;
        var child = tree.Child.ShouldNotBeNull();
        var grandchild = child.Child.ShouldNotBeNull();
        grandchild.Limit.ShouldBe(3);
        grandchild.Child.ShouldBeNull();
        tree.Branches.Single().Branches.Single().Limit.ShouldBe(6);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Tree:Child:Child:Limit")]
    [InlineData("Tree:Child:Branches:0:Limit")]
    [InlineData("Tree:Branches:0:Branches:0:Limit")]
    public async Task A_value_missing_below_a_repeated_settings_type_stops_the_host(string missing)
    {
        var settings = Tree();
        settings.Remove(missing);
        using var host = TreeHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, missing).ShouldBeTrue(refused.Message);
        Names(refused.Message, "Tree:Limit").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task Settings_built_through_a_constructor_are_read()
    {
        using var host = FleetHost(Fleet());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var fleet = host.Services.GetRequiredService<IOptions<FleetSettings>>().Value;
        var primary = fleet.Primary.ShouldNotBeNull();
        var gateway = fleet.Gateway.ShouldNotBeNull();
        primary.Name.ShouldBe("main");
        gateway.Host.ShouldBe("gateway.local");
        fleet.Targets.Single().Limit.ShouldBe(4);
        fleet.Archive.Single().Name.ShouldBe("cold");
        fleet.Mirrors["eu"].Limit.ShouldBe(6);
        var station = fleet.Station.ShouldNotBeNull();
        station.Relay.Host.ShouldBe("relay.local");
        station.Relay.Port.ShouldBe(8443);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Fleet:Primary:Name")]
    [InlineData("Fleet:Primary:Limit")]
    [InlineData("Fleet:Gateway:Host")]
    [InlineData("Fleet:Gateway:Port")]
    [InlineData("Fleet:Targets:0:Name")]
    [InlineData("Fleet:Targets:0:Limit")]
    [InlineData("Fleet:Archive:0:Limit")]
    [InlineData("Fleet:Mirrors:eu:Limit")]
    public async Task A_value_missing_from_settings_built_through_a_constructor_stops_the_host(string missing)
    {
        var settings = Fleet();
        settings.Remove(missing);
        using var host = FleetHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, missing).ShouldBeTrue(refused.Message);
        Names(refused.Message, "Fleet:Mirrors:eu:Name").ShouldBeFalse(refused.Message);
    }

    [Fact]
    public async Task A_section_present_but_empty_is_missing()
    {
        var settings = Fleet();
        settings.Remove("Fleet:Primary:Name");
        settings.Remove("Fleet:Primary:Limit");
        settings["Fleet:Primary"] = string.Empty;
        using var host = FleetHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Fleet:Primary").ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task Settings_only_a_constructor_can_build_do_not_start_the_host()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Endpoint:Name"] = "main" });
        builder.Services.AddValidatedSettings<Endpoint>(builder.Configuration, "Endpoint");
        using var host = builder.Build();

        await Should.ThrowAsync<MissingMethodException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_key_given_as_one_Base64_value_is_read()
    {
        using var host = CodecHost(Codec());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var codec = host.Services.GetRequiredService<IOptions<CodecSettings>>().Value;
        string.Join(",", codec.Key).ShouldBe("1,2,3");
        codec.Quotas["eu"].ShouldBe(5);
        codec.Sizes.Single().ShouldBe(7);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_key_that_is_not_Base64_stops_the_host_naming_it()
    {
        var settings = Codec();
        settings["Codec:Key"] = "not Base64!";
        using var host = CodecHost(settings);

        var refused = await Should.ThrowAsync<InvalidOperationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Codec:Key").ShouldBeTrue(refused.Message);
    }

    [Theory]
    [InlineData("Codec:Quotas:eu", "not-an-int")]
    [InlineData("Codec:Sizes:0", "seven")]
    public async Task An_element_the_binder_cannot_read_stops_the_host_naming_it(
        string setting,
        string value)
    {
        var settings = Codec();
        settings[setting] = value;
        using var host = CodecHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, setting).ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task An_entry_held_before_binding_and_keys_the_binder_converts_are_read()
    {
        using var host = RegionsHost(Regions());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var regions = host.Services.GetRequiredService<IOptions<RegionSettings>>().Value;
        regions.Relays["eu"].Host.ShouldBe("relay.local");
        regions.Relays["eu"].Port.ShouldBe(8443);
        regions.Shards[1].ShouldBe(5);
        regions.Shards[2].ShouldBe(6);
        regions.Windows[DayOfWeek.Friday].ShouldBe(2);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Regions:Relays:eu:Port", "x")]
    [InlineData("Regions:Shards:one", "5")]
    [InlineData("Regions:Windows:someday", "2")]
    public async Task An_entry_the_binder_cannot_read_stops_the_host_naming_it(
        string setting,
        string value)
    {
        var settings = Regions();
        settings[setting] = value;
        using var host = RegionsHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, setting).ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task A_read_only_set_keeps_one_of_two_equal_elements_and_what_the_binder_never_fills_needs_none()
    {
        using var host = ShapesHost(Shapes());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var shapes = host.Services.GetRequiredService<IOptions<ShapeSettings>>().Value;
        shapes.Tags.Count.ShouldBe(1);
        shapes.Codes.Count.ShouldBe(0);
        shapes.Pending.Count.ShouldBe(0);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_dictionary_known_only_by_its_generic_interface_is_read()
    {
        using var host = ShapesHost(Shapes());

        await host.StartAsync(TestContext.Current.CancellationToken);

        IDictionary<string, object?> limits = host.Services.GetRequiredService<IOptions<ShapeSettings>>().Value.Limits;
        limits["Maximum"].ShouldBe("5");
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Shapes:Tags:1")]
    [InlineData("Shapes:Limits:Maximum")]
    public async Task A_blank_value_in_a_set_or_a_generic_dictionary_stops_the_host_naming_it(string setting)
    {
        var settings = Shapes();
        settings[setting] = string.Empty;
        using var host = ShapesHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, setting).ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task Children_under_a_plain_object_the_binder_drops_stop_the_host_naming_it()
    {
        var settings = Shapes();
        settings["Shapes:Limits:Nested:Depth"] = "3";
        using var host = ShapesHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Shapes:Limits:Nested").ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task An_object_holding_an_instance_and_a_type_built_through_its_public_constructor_are_read()
    {
        using var host = HeldHost(Held());

        await host.StartAsync(TestContext.Current.CancellationToken);

        var held = host.Services.GetRequiredService<IOptions<HeldSettings>>().Value;
        var codes = (held.Codes as int[]).ShouldNotBeNull();
        var retry = (held.Retry as RetryLimits).ShouldNotBeNull();
        var beacon = held.Beacon.ShouldNotBeNull();
        retry.Delay.ShouldBe(TimeSpan.FromSeconds(2));
        beacon.Interval.ShouldBe(45);
        codes.Single().ShouldBe(1);
        await host.StopAsync(TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData("Held:Retry:Delay")]
    [InlineData("Held:Beacon:Interval")]
    public async Task A_value_missing_from_an_object_s_instance_or_a_public_constructor_stops_the_host_naming_it(
        string setting)
    {
        var settings = Held();
        settings.Remove(setting);
        using var host = HeldHost(settings);

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, setting).ShouldBeTrue(refused.Message);
    }

    private static Dictionary<string, string?> Held() =>
        new()
        {
            ["Held:Retry:Attempts"] = "4",
            ["Held:Retry:Delay"] = "00:00:02",
            ["Held:Beacon:Interval"] = "45",
            ["Held:Beacon:Name"] = "north",
        };

    [Fact]
    public async Task A_section_missing_from_an_object_held_by_an_object_stops_the_host_naming_it()
    {
        using var host = SettingsHost<NestedHeldSettings>(
            new Dictionary<string, string?> { ["Nested:Group:Attempts"] = "2" },
            "Nested");

        var refused = await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));

        Names(refused.Message, "Nested:Group:Limits").ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task A_key_is_read_with_the_current_culture_s_positive_sign_as_the_binder_reads_it()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.PositiveSign = "p";

        Task<Dictionary<int, int>> Keyed(string key) => KeyedLimitsAsync(culture, key);
        var limits = await Keyed("p2");

        limits[2].ShouldBe(5);
        var refused = await Should.ThrowAsync<OptionsValidationException>(() => Keyed("+2"));
        Names(refused.Message, "Keyed:Limits:+2").ShouldBeTrue(refused.Message);
    }

    [Fact]
    public async Task A_key_is_read_with_the_current_culture_s_negative_sign_as_the_binder_reads_it()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NegativeSign = "\u2212";

        var limits = await KeyedLimitsAsync(culture, "\u22121");

        limits[-1].ShouldBe(5);
    }

    private static async Task<Dictionary<int, int>> KeyedLimitsAsync(
        CultureInfo culture,
        string key)
    {
        var current = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = culture;
        try
        {
            using var host = SettingsHost<KeyedSettings>(
                new Dictionary<string, string?> { [$"Keyed:Limits:{key}"] = "5" },
                "Keyed");
            await host.StartAsync(TestContext.Current.CancellationToken);
            var limits = host.Services.GetRequiredService<IOptions<KeyedSettings>>().Value.Limits;
            await host.StopAsync(TestContext.Current.CancellationToken);
            return limits;
        }
        finally
        {
            CultureInfo.CurrentCulture = current;
        }
    }

    private static IHost SettingsHost<TSettings>(
        Dictionary<string, string?> settings,
        string section)
        where TSettings : class
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<TSettings>(builder.Configuration, section);
        return builder.Build();
    }

    private static IHost HeldHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<HeldSettings>(builder.Configuration, "Held");
        return builder.Build();
    }

    private static Dictionary<string, string?> Shapes() =>
        new()
        {
            ["Shapes:Tags:0"] = "a",
            ["Shapes:Tags:1"] = "a",
            ["Shapes:Codes:0"] = "5",
            ["Shapes:Codes:1"] = "5",
            ["Shapes:Limits:Maximum"] = "5",
        };

    private static IHost ShapesHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<ShapeSettings>(builder.Configuration, "Shapes");
        return builder.Build();
    }

    private static Dictionary<string, string?> Regions() =>
        new()
        {
            ["Regions:Relays:eu:Port"] = "8443",
            ["Regions:Shards:01"] = "5",
            ["Regions:Shards:+2"] = "6",
            ["Regions:Windows:friday"] = "2",
        };

    private static IHost RegionsHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<RegionSettings>(builder.Configuration, "Regions");
        return builder.Build();
    }

    // Compared by ordinal, as every assertion library compares: a path named in another case is not the path a user sets.
    private static bool Names(
        string message,
        string setting) =>
        message.Contains(setting, StringComparison.Ordinal);

    private static Dictionary<string, string?> Codec() =>
        new()
        {
            ["Codec:Key"] = "AQID",
            ["Codec:Quotas:eu"] = "5",
            ["Codec:Sizes:0"] = "7",
        };

    private static IHost CodecHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<CodecSettings>(builder.Configuration, "Codec");
        return builder.Build();
    }

    private static Dictionary<string, string?> Tree() =>
        new()
        {
            ["Tree:Label"] = "root",
            ["Tree:Limit"] = "1",
            ["Tree:Child:Label"] = "child",
            ["Tree:Child:Limit"] = "2",
            ["Tree:Child:Child:Label"] = "grandchild",
            ["Tree:Child:Child:Limit"] = "3",
            ["Tree:Child:Branches:0:Label"] = "child branch",
            ["Tree:Child:Branches:0:Limit"] = "4",
            ["Tree:Branches:0:Label"] = "branch",
            ["Tree:Branches:0:Limit"] = "5",
            ["Tree:Branches:0:Branches:0:Label"] = "twig",
            ["Tree:Branches:0:Branches:0:Limit"] = "6",
        };

    private static IHost TreeHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<SettingsNode>(builder.Configuration, "Tree");
        return builder.Build();
    }

    private static Dictionary<string, string?> Fleet() =>
        new()
        {
            ["Fleet:Primary:Name"] = "main",
            ["Fleet:Primary:Limit"] = "2",
            ["Fleet:Gateway:Host"] = "gateway.local",
            ["Fleet:Gateway:Port"] = "8080",
            ["Fleet:Targets:0:Name"] = "warm",
            ["Fleet:Targets:0:Limit"] = "4",
            ["Fleet:Archive:0:Name"] = "cold",
            ["Fleet:Archive:0:Limit"] = "5",
            ["Fleet:Mirrors:eu:Name"] = "eu-west",
            ["Fleet:Mirrors:eu:Limit"] = "6",
            ["Fleet:Station:Name"] = "north",
            ["Fleet:Station:Relay:Port"] = "8443",
        };

    private static IHost FleetHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<FleetSettings>(builder.Configuration, "Fleet");
        return builder.Build();
    }

    private static Dictionary<string, string?> Batches() =>
        new()
        {
            ["Batches:Retry:Attempts"] = "4",
            ["Batches:Retry:Delay"] = "00:00:02",
            ["Batches:Backoff:Attempts"] = "2",
            ["Batches:Backoff:Delay"] = "00:00:05",
            ["Batches:Targets:0:Name"] = "cold",
            ["Batches:Targets:0:Timeout"] = "00:02:00",
            ["Batches:Mirrors:eu:Name"] = "eu-west",
            ["Batches:Mirrors:eu:Timeout"] = "00:00:45",
            ["Batches:Replicas:0:Name"] = "warm",
            ["Batches:Replicas:0:Timeout"] = "00:01:00",
        };

    private static IHost BatchesHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<BatchSettings>(builder.Configuration, "Batches");
        return builder.Build();
    }

    private static Dictionary<string, string?> Archives() =>
        new()
        {
            ["Archives:Limits:MaxRows"] = "500",
            ["Archives:Limits:Timeout"] = "00:01:00",
            ["Archives:Limits:Retry:Attempts"] = "5",
            ["Archives:Limits:Retry:Delay"] = "00:00:02",
            ["Archives:Targets:0:Name"] = "cold",
            ["Archives:Targets:0:Timeout"] = "00:02:00",
            ["Archives:Mirrors:eu:Name"] = "eu-west",
            ["Archives:Mirrors:eu:Timeout"] = "00:00:45",
        };

    private static IHost ArchivesHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<ArchiveSettings>(builder.Configuration, "Archives");
        return builder.Build();
    }

    private static IHost ImportsHost(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<ImportLimits>(builder.Configuration, "Imports");
        return builder.Build();
    }

    private static IHost Host(Dictionary<string, string?> settings)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddValidatedSettings<ExportLimits>(builder.Configuration, "Exports");
        return builder.Build();
    }
}

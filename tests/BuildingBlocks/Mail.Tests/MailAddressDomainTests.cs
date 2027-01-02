using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using MimeKit;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail.Tests;

/// <summary>
/// An address mail is sent from or to has a domain. MailKit's parser refuses a bare <c>noreply</c> but parses
/// <c>Name &lt;noreply&gt;</c>, so the start and the send both ask for the domain too.
/// </summary>
public class MailAddressDomainTests
{
    private const string ServerKey = "ConnectionStrings:mail";

    private const string FromKey = "Mail:From";

    private static readonly OutgoingMail Invitation = new("anna@example.org", "Einladung", "Text");

    [Theory]
    [InlineData("noreply")]
    [InlineData("<noreply>")]
    [InlineData("PharmaTraining <noreply>")]
    [InlineData("")]
    [InlineData("noreply@@example.com")]
    public async Task Outside_development_a_host_whose_sender_address_cannot_send_does_not_start_and_names_the_setting(string address)
    {
        using var host = ProductionHost(address);

        var refused = await Should.ThrowAsync<OptionsValidationException>(
            () => host.StartAsync(TestContext.Current.CancellationToken));

        refused.Failures.ShouldHaveSingleItem().ShouldStartWith(FromKey, Case.Sensitive);
    }

    [Theory]
    [InlineData("noreply")]
    [InlineData("<noreply>")]
    [InlineData("PharmaTraining <noreply>")]
    [InlineData("")]
    [InlineData("noreply@@example.com")]
    public async Task A_send_from_an_address_that_cannot_send_fails_before_the_server_and_names_the_setting(string address)
    {
        await using var server = new SmtpTestServer();
        var sender = new SmtpMailSender(Settings.Of((ServerKey, server.ConnectionString), (FromKey, address)));

        var refused = await Should.ThrowAsync<MailNotSentException>(
            () => sender.SendAsync(Invitation, TestContext.Current.CancellationToken));

        refused.Message.ShouldContain(FromKey, Case.Sensitive);
        refused.MayHaveBeenDelivered.ShouldBeFalse();
        server.Messages.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("noreply@example.com")]
    [InlineData("PharmaTraining <noreply@example.com>")]
    public async Task A_sender_address_with_a_domain_starts_the_host_and_sends(string address)
    {
        using var host = ProductionHost(address);
        await host.StartAsync(TestContext.Current.CancellationToken);
        await host.StopAsync(TestContext.Current.CancellationToken);
        await using var server = new SmtpTestServer();
        var sender = new SmtpMailSender(Settings.Of((ServerKey, server.ConnectionString), (FromKey, address)));

        await sender.SendAsync(Invitation, TestContext.Current.CancellationToken);

        server.Messages.ShouldHaveSingleItem().ShouldContain($"From: {address}", Case.Sensitive);
    }

    [Theory]
    [InlineData("anna")]
    [InlineData("<anna>")]
    [InlineData("Anna <anna>")]
    public void A_recipient_without_a_domain_is_refused(string to)
    {
        var mail = new OutgoingMail(to, "Betreff", "Text");
        var from = new MailboxAddress(string.Empty, "noreply@example.com");

        Should.Throw<GuardException>(() => SmtpMailSender.Compose(mail, from));
    }

    private static IHost ProductionHost(string from)
    {
        var settings = new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Production,
            DisableDefaults = true,
        };
        var builder = Host.CreateApplicationBuilder(settings);
        Dictionary<string, string?> values = new()
        {
            [ServerKey] = "smtp://user:secret@mail.example:587",
            [FromKey] = from,
            ["Frontend:BaseUrl"] = "https://app.example",
        };
        builder.Configuration.AddInMemoryCollection(values);
        builder.Services.AddModuleMail(builder.Configuration);
        return builder.Build();
    }
}

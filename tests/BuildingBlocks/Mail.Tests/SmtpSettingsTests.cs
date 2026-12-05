using MailKit.Security;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Mail.Tests;

/// <summary>
/// The SMTP server is the connection string <c>mail</c>: <c>smtp://[user[:password]@]host[:port]</c> or <c>smtps://…</c>.
/// A password never travels in clear, and never appears in an error.
/// </summary>
public class SmtpSettingsTests
{
    private const string Key = "ConnectionStrings:mail";

    private const string UnencryptedHost = "Mail:UnencryptedHost";

    [Fact]
    public void A_server_without_credentials_uses_tls_when_it_offers_it()
    {
        var settings = SmtpSettings.From(Settings.Of((Key, "smtp://localhost:1025")));

        settings.Host.ShouldBe("localhost");
        settings.Port.ShouldBe(1025);
        settings.User.ShouldBeNull();
        settings.Password.ShouldBeNull();
        settings.Security.ShouldBe(SecureSocketOptions.StartTlsWhenAvailable);
    }

    [Theory]
    [InlineData("smtp://mail.example")]
    [InlineData("smtp://mail.example:1025")]
    [InlineData("smtp://10.0.0.5:25")]
    [InlineData("smtp://192.168.1.20")]
    [InlineData("smtp://localhost.mail.example")]
    [InlineData("smtp://mailpit")]
    public void A_server_that_is_not_loopback_requires_starttls_even_without_credentials(string value) =>
        SmtpSettings.From(Settings.Of((Key, value))).Security.ShouldBe(SecureSocketOptions.StartTls);

    [Theory]
    [InlineData("smtp://localhost:1025")]
    [InlineData("smtp://127.0.0.1:1025")]
    [InlineData("smtp://[::1]:1025")]
    public void A_loopback_server_without_credentials_uses_tls_only_when_it_offers_it(string value) =>
        SmtpSettings.From(Settings.Of((Key, value))).Security.ShouldBe(SecureSocketOptions.StartTlsWhenAvailable);

    // Staging's Mailpit runs inside the Container Apps environment, whose traffic between apps is encrypted, and presents no
    // certificate anything trusts: the AppHost names it in Mail:UnencryptedHost there, and nowhere else (#130).
    [Fact]
    public void The_host_named_as_unencrypted_takes_mail_without_tls_when_no_credential_goes_with_it()
    {
        var settings = SmtpSettings.From(Settings.Of((Key, "smtp://mailpit:1025"), (UnencryptedHost, "mailpit")));

        settings.Host.ShouldBe("mailpit");
        settings.Port.ShouldBe(1025);
        settings.Security.ShouldBe(SecureSocketOptions.StartTlsWhenAvailable);
    }

    [Fact]
    public void A_credential_never_goes_to_the_unencrypted_host_without_tls()
    {
        var settings = SmtpSettings.From(Settings.Of(
            (Key, "smtp://user:secret@mailpit:1025"),
            (UnencryptedHost, "mailpit")));

        settings.Security.ShouldBe(SecureSocketOptions.StartTls);
    }

    [Theory]
    [InlineData("smtp://mail.example:587")]
    [InlineData("smtp://mailpit.example:1025")]
    [InlineData("smtp://mailpi:1025")]
    public void Any_other_host_still_requires_starttls_when_an_unencrypted_host_is_named(string value) =>
        SmtpSettings.From(Settings.Of(
            (Key, value),
            (UnencryptedHost, "mailpit"))).Security.ShouldBe(SecureSocketOptions.StartTls);

    [Fact]
    public void A_server_with_credentials_requires_starttls_and_its_credentials_are_url_decoded()
    {
        var settings = SmtpSettings.From(Settings.Of((Key, "smtp://user:p%40ss@mail.example:587")));

        settings.Host.ShouldBe("mail.example");
        settings.Port.ShouldBe(587);
        settings.User.ShouldBe("user");
        settings.Password.ShouldBe("p@ss");
        settings.Security.ShouldBe(SecureSocketOptions.StartTls);
    }

    [Fact]
    public void Smtps_connects_with_tls_on_port_465_by_default()
    {
        var settings = SmtpSettings.From(Settings.Of((Key, "smtps://mail.example")));

        settings.Host.ShouldBe("mail.example");
        settings.Port.ShouldBe(465);
        settings.Security.ShouldBe(SecureSocketOptions.SslOnConnect);
    }

    [Fact]
    public void Smtp_without_a_port_uses_port_25() =>
        SmtpSettings.From(Settings.Of((Key, "smtp://mail.example"))).Port.ShouldBe(25);

    [Theory]
    [InlineData("http://user:s3cret@mail.example")]
    [InlineData("smtp://")]
    [InlineData("user:s3cret@mail.example:25")]
    [InlineData("")]
    [InlineData(null)]
    public void A_missing_or_unusable_connection_string_is_named_without_its_password(string? value)
    {
        var refused = Should.Throw<InvalidOperationException>(() => SmtpSettings.From(Settings.Of((Key, value))));

        refused.Message.ShouldContain(Key);
        refused.Message.ShouldNotContain("s3cret");
    }

    [Theory]
    [InlineData("smtp://user:42/Ab9s3cret@smtp.example:587")]
    [InlineData("smtp://user:42?Ab9s3cret@smtp.example:587")]
    [InlineData("smtp://user:42#Ab9s3cret@smtp.example:587")]
    [InlineData("smtp://mail.example/inbox")]
    [InlineData("smtp://mail.example?route=s3cret")]
    [InlineData("smtp://mail.example#s3cret")]
    public void A_connection_string_with_a_path_query_or_fragment_is_refused_rather_than_read_as_another_host(string value)
    {
        // A password with a "/", "?" or "#" that nothing escaped makes the user the host: smtp://user:42/… is host user.
        var refused = Should.Throw<InvalidOperationException>(() => SmtpSettings.From(Settings.Of((Key, value))));

        refused.Message.ShouldContain(Key);
        refused.Message.ShouldNotContain("s3cret");
    }

    [Fact]
    public void A_connection_string_ending_in_a_slash_names_its_server() =>
        SmtpSettings.From(Settings.Of((Key, "smtp://mail.example:587/"))).Host.ShouldBe("mail.example");
}

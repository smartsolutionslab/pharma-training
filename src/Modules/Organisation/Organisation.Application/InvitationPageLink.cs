namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

/// <summary>The web app's address that opens one invitation, as its mail prints it. It holds the invitation's secret.</summary>
public sealed record InvitationPageLink : IValueObject<Uri>
{
    private InvitationPageLink(Uri value) => Value = value;

    public Uri Value { get; }

    public static InvitationPageLink From(Uri value)
    {
        Ensure.That(value).IsNotNull();
        Ensure.That(value.OriginalString, nameof(value)).Satisfies(
            _ => value.IsAbsoluteUri,
            "must be an absolute address.");
        return new InvitationPageLink(value);
    }

    /// <summary>Never the secret in the link, so no log or record print shows it; read <see cref="Value"/> for the mail.</summary>
    public override string ToString() => "InvitationPageLink { *** }";
}

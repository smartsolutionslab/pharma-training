namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Documents;

/// <summary>The web app's address that verifies one certificate, as its PDF prints it and its QR code holds it.</summary>
public sealed record VerificationLink : IValueObject<Uri>
{
    private VerificationLink(Uri value) => Value = value;

    public Uri Value { get; }

    public static VerificationLink From(Uri value)
    {
        Ensure.That(value).IsNotNull();
        Ensure.That(value.OriginalString, nameof(value)).Satisfies(
            _ => value.IsAbsoluteUri,
            "must be an absolute address.");
        return new VerificationLink(value);
    }

    public override string ToString() => Value.AbsoluteUri;
}

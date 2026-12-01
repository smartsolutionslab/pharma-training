namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

/// <summary>What became of the confirmation mail of an erasure.</summary>
public enum ErasureConfirmation
{
    /// <summary>Not handled yet: the mail is due.</summary>
    Pending,

    /// <summary>Mailed: at least one of the person's addresses took the mail.</summary>
    Mailed,

    /// <summary>No address was held for the person (neither Organisation's nor a verified account address), so nothing was mailed.</summary>
    NoAddress,

    /// <summary>Addresses were held for the person, but the mail server refused every one of them for good (#512).</summary>
    Refused,
}

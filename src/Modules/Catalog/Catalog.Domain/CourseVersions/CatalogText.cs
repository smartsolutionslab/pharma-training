namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>The one check every text Catalog stores shares: PostgreSQL refuses a NUL character in text.</summary>
internal static class CatalogText
{
    public const string NoNul = "must not contain a NUL character.";

    public static bool HoldsNoNul(string text) => !text.Contains('\0', StringComparison.Ordinal);
}

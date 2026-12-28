namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;

/// <summary>The one check every text Catalog stores shares: PostgreSQL refuses a NUL character in text.</summary>
internal static class CatalogText
{
    extension(EnsuredString text)
    {
        public EnsuredString HasNoNulCharacter() =>
            text.Satisfies(
                value => !value.Contains('\0', StringComparison.Ordinal),
                "must not contain a NUL character.");
    }
}

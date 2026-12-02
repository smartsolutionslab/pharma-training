namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>Reads a file the seeder embeds as data (the catalog and the media manifest), by its logical name.</summary>
internal static class EmbeddedResource
{
    public static string Read(string name)
    {
        using var stream = typeof(EmbeddedResource).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The seeder embeds no {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

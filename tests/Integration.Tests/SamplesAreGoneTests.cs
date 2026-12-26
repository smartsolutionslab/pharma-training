using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Aspire.Hosting.Testing;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The generated samples are removed from the seven modules (#507, docs/adr/0055): no sample route and no
/// <c>permissions/manage</c> probe is mapped, for the assistant either (#709), the OpenAPI document names neither them
/// nor a <c>&lt;Module&gt;Sample</c> schema, and the seven modules' databases have each dropped the sample table by a
/// migration applied after <c>20261118000000_CreateSamples</c>, which stays in the history. The rows name the modules
/// explicitly, so a module <c>fabric add-module</c> adds later, with its sample, is not held by them.
/// </summary>
[Trait("Module", "All")]
public class SamplesAreGoneTests(AspireFixture aspire)
{
    private const string CreateSamples = "20261118000000_CreateSamples";

    [Theory]
    [InlineData("organisation")]
    [InlineData("editorial")]
    [InlineData("certification")]
    [InlineData("compliance")]
    [InlineData("catalog")]
    [InlineData("learning")]
    [InlineData("assessment")]
    [InlineData("assistant")]
    public async Task The_sample_routes_are_not_mapped(string module)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("developer");

        List<string> answers = [];
        foreach (var request in Requests(module))
        {
            using var response = await client.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.StatusCode != HttpStatusCode.NotFound || body.Contains(
                "sample-not-found",
                StringComparison.Ordinal))
            {
                answers.Add($"{request.Method} {request.RequestUri} answered {(int)response.StatusCode} {response.StatusCode} {body}");
            }

            request.Dispose();
        }

        answers.ShouldBeEmpty($"{module}'s sample routes and its probe should not be mapped: 404, without a sample's code.");
    }

    [Theory]
    [InlineData("organisation", "Organisation")]
    [InlineData("editorial", "Editorial")]
    [InlineData("certification", "Certification")]
    [InlineData("compliance", "Compliance")]
    [InlineData("catalog", "Catalog")]
    [InlineData("learning", "Learning")]
    [InlineData("assessment", "Assessment")]
    [InlineData("assistant", "Assistant")]
    public async Task The_openapi_document_has_no_sample(
        string module,
        string moduleName)
    {
        using var client = aspire.CreateHostClient();
        var document = JsonNode.Parse(await client.GetStringAsync(
            new Uri("/openapi/v1.json", UriKind.Relative),
            TestContext.Current.CancellationToken))!;

        var paths = (document["paths"]?.AsObject() ?? [])
            .Select(path => path.Key)
            .Where(path => path.StartsWith(
                $"/{module}/samples",
                StringComparison.Ordinal) || path == $"/{module}/permissions/manage")
            .ToList();
        var schemas = (document["components"]?["schemas"]?.AsObject() ?? [])
            .Select(schema => schema.Key)
            .Where(schema => schema.Contains($"{moduleName}Sample", StringComparison.Ordinal))
            .ToList();

        document.ShouldSatisfyAllConditions(
            () => paths.ShouldBeEmpty($"The OpenAPI document still describes {module}'s sample or its probe."),
            () => schemas.ShouldBeEmpty($"The OpenAPI document still has {moduleName}'s sample schemas."));
    }

    [Theory]
    [InlineData("organisation", "samples", "_DropSamples")]
    [InlineData("editorial", "samples", "_DropSamples")]
    [InlineData("certification", "samples", "_DropSamples")]
    [InlineData("compliance", "samples", "_DropSamples")]
    [InlineData("catalog", "samples", "_DropSamples")]
    [InlineData("learning", "sample_summaries", "_DropSampleSummaries")]
    [InlineData("assessment", "sample_summaries", "_DropSampleSummaries")]
    public async Task The_sample_table_is_dropped_after_it_was_created(
        string module,
        string table,
        string dropSuffix)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await aspire.App.GetConnectionStringAsync($"{module}-database", cancellationToken)
            ?? throw new InvalidOperationException($"The {module} database has no connection string.");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        await using var regclass = new NpgsqlCommand("select to_regclass(@name)::text", connection);
        regclass.Parameters.AddWithValue("name", $"{module}.{table}");
        var found = await regclass.ExecuteScalarAsync(cancellationToken);

        await using var history = new NpgsqlCommand(
            $"select \"MigrationId\" from {module}.\"__EFMigrationsHistory\" order by \"MigrationId\"",
            connection);
        List<string> migrations = [];
        await using (var reader = await history.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                migrations.Add(reader.GetString(0));
            }
        }

        var applied = string.Join(", ", migrations);
        var drops = migrations.SkipWhile(migration => migration != CreateSamples).Skip(1).Where(migration => migration.EndsWith(
            dropSuffix,
            StringComparison.Ordinal)).ToList();
        migrations.ShouldSatisfyAllConditions(
            () => (found as string).ShouldBeNull($"The table {module}.{table} still exists."),
            () => migrations.ShouldContain(
                CreateSamples,
                $"{module}'s migration history lost {CreateSamples}: {applied}"),
            () => drops.ShouldNotBeEmpty($"{module}'s migration history has no migration ending in {dropSuffix} after {CreateSamples}: {applied}"));
    }

    private static IEnumerable<HttpRequestMessage> Requests(string module)
    {
        yield return new HttpRequestMessage(HttpMethod.Get, new Uri($"/{module}/samples", UriKind.Relative));
        yield return new HttpRequestMessage(
            HttpMethod.Get,
            new Uri($"/{module}/samples/{Guid.CreateVersion7()}", UriKind.Relative));
        yield return new HttpRequestMessage(
            HttpMethod.Post,
            new Uri($"/{module}/samples", UriKind.Relative))
        { Content = JsonContent.Create(new { name = "x" }) };
        yield return new HttpRequestMessage(HttpMethod.Get, new Uri($"/{module}/permissions/manage", UriKind.Relative));
    }
}

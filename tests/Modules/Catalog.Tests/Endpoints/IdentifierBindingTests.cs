using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.Endpoints;

/// <summary>
/// A course version's id in the route that can be none, the empty Guid or no Guid at all, is refused as it is bound:
/// 400 <c>invalid-argument</c>, before the query runs. A well-formed id of nothing stays 404, and a token that names no
/// person is refused before anything is bound.
/// </summary>
public class IdentifierBindingTests
{
    private const string Empty = "00000000-0000-0000-0000-000000000000";
    private const string Unknown = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";

    [Theory]
    [InlineData(Empty)]
    [InlineData("not-a-guid")]
    public async Task An_id_that_can_be_none_is_an_invalid_argument(string id)
    {
        var answer = await GetVersionAsync(id, Guid.CreateVersion7());

        answer.ShouldBe(new CatalogHost.Answer(HttpStatusCode.BadRequest, "invalid-argument"));
    }

    [Fact]
    public async Task An_unknown_id_is_not_found()
    {
        var answer = await GetVersionAsync(Unknown, Guid.CreateVersion7());

        answer.ShouldBe(new CatalogHost.Answer(HttpStatusCode.NotFound, "catalog.course-version-not-found"));
    }

    [Theory]
    [InlineData(Unknown)]
    [InlineData(Empty)]
    public async Task A_token_without_a_person_is_refused_whatever_the_id(string id)
    {
        var answer = await GetVersionAsync(id, subject: null);

        answer.ShouldBe(new CatalogHost.Answer(HttpStatusCode.Forbidden, "catalog.identity-incomplete"));
    }

    private static async Task<CatalogHost.Answer> GetVersionAsync(
        string id,
        Guid? subject)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var host = await CatalogHost.StartAsync(cancellationToken);
        return await host.GetAsync($"/catalog/course-versions/{id}", subject, cancellationToken);
    }
}

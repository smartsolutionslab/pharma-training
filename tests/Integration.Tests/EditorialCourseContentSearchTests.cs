using System.Net;
using System.Net.Http.Json;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The search of published course content through the edge (#616 D8): any signed-in user, <c>visitor</c> without a
/// role included, finds a published version's text chapter by a word only it holds, once Editorial's local request has
/// indexed it; a draft's text is never found; after the version is retired its word is no longer found. Without a token
/// the edge answers 401, and a count above eight is a 400 with the module's code. The run gives Editorial the fixture's
/// embeddings stand-in (D9), which embeds by word hashes, so a question of one word is nearest to the passages that
/// hold it.
/// </summary>
[Collection(EditorialDrafts.Name)]
public class EditorialCourseContentSearchTests(AspireFixture aspire)
{
    private static readonly TimeSpan Within = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    [Fact]
    public async Task A_published_chapter_is_found_its_draft_never_and_after_retiring_no_longer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var visitor = await aspire.CreateHostClientAsync("visitor");
        var publishedWord = $"Desinfektionsplan{Guid.CreateVersion7():N}";
        var draftWord = $"Entwurfsnotiz{Guid.CreateVersion7():N}";

        var draft = await ReadyToSubmitAsync(editor, cancellationToken);
        var chapter = await AddTextChapterAsync(
            editor,
            draft.Id,
            "Flächendesinfektion",
            $"Der Plan hängt am Rezepturplatz.\n\nEr heißt {publishedWord} und gilt täglich.",
            cancellationToken);
        await SubmitAsync(editor, draft.Id, cancellationToken);
        await ApproveAllAsync(editor, draft.Id, cancellationToken);
        await PublishAsync(publisher, draft.Id, cancellationToken);

        var found = await Eventually.UntilAsync(
            token => SearchAsync(visitor, publishedWord, token),
            search => Holds(search, publishedWord),
            Within,
            Interval,
            cancellationToken);
        found.Status.ShouldBe(HttpStatusCode.OK, found.Body);
        var nearest = found.Passages[0];
        nearest.Text.ShouldContain(publishedWord, customMessage: "the nearest passage holds the only word asked");
        nearest.CourseId.ShouldBe(draft.CourseId);
        nearest.CourseVersionId.ShouldBe(draft.Id);
        nearest.ChapterId.ShouldBe(chapter);
        nearest.ChapterTitle.ShouldBe("Flächendesinfektion");
        nearest.CourseTitle.ShouldStartWith("Hygiene ");

        var successor = await DraftNextAsync(editor, draft.Id, cancellationToken);
        await AddTextChapterAsync(
            editor,
            successor,
            "Entwurf",
            $"Noch nicht freigegeben: {draftWord}.",
            cancellationToken);
        await ShouldNotFindAsync(visitor, draftWord, cancellationToken);

        using (var retired = await StepAsync(editor, draft.Id, "retire", cancellationToken))
        {
            retired.StatusCode.ShouldBe(HttpStatusCode.OK, await retired.Content.ReadAsStringAsync(cancellationToken));
        }

        var gone = await Eventually.UntilAsync(
            token => SearchAsync(visitor, publishedWord, token),
            search => search.Status == HttpStatusCode.OK && !Holds(search, publishedWord),
            Within,
            Interval,
            cancellationToken);
        gone.Status.ShouldBe(HttpStatusCode.OK, gone.Body);
        gone.Passages.ShouldNotContain(
            hit => hit.Text.Contains(publishedWord, StringComparison.Ordinal),
            "a retired version's text is not found");
        gone.Passages.ShouldNotContain(hit => hit.CourseVersionId == draft.Id);
        await ShouldNotFindAsync(visitor, draftWord, cancellationToken);
    }

    [Fact]
    public async Task A_caller_without_a_token_gets_401()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var anonymous = aspire.CreateHostClient();

        using var response = await anonymous.GetAsync(SearchUri("Händehygiene", count: null), cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task A_count_of_nine_gets_400_with_the_modules_code()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var visitor = await aspire.CreateHostClientAsync("visitor");

        using var response = await visitor.GetAsync(SearchUri("Händehygiene", count: 9), cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
        (await CodeOfAsync(response, cancellationToken)).ShouldBe("editorial.invalid-search-count");
    }

    private static async Task<Guid> AddTextChapterAsync(
        HttpClient editor,
        Guid version,
        string title,
        string text,
        CancellationToken cancellationToken)
    {
        var chapters = new Uri($"/editorial/course-versions/{version}/chapters", UriKind.Relative);
        using var added = await editor.PostAsJsonAsync(chapters, new { title, text }, cancellationToken);
        added.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            $"POST {chapters} answered {(int)added.StatusCode}: {await added.Content.ReadAsStringAsync(cancellationToken)}");
        return await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    /// <summary>The search answers, and no passage it found holds the word.</summary>
    private static async Task ShouldNotFindAsync(
        HttpClient client,
        string word,
        CancellationToken cancellationToken)
    {
        var search = await SearchAsync(client, word, cancellationToken);

        search.Status.ShouldBe(HttpStatusCode.OK, search.Body);
        search.Passages.ShouldNotContain(
            hit => hit.Text.Contains(word, StringComparison.Ordinal),
            "a draft's text is never found");
    }

    private static bool Holds(
        Search search,
        string word) =>
        search.Status == HttpStatusCode.OK
        && search.Passages.Any(hit => hit.Text.Contains(word, StringComparison.Ordinal));

    private static async Task<Search> SearchAsync(
        HttpClient client,
        string question,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(SearchUri(question, count: null), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (response.StatusCode != HttpStatusCode.OK) return new Search(response.StatusCode, body, []);

        var answer = await response.Content.ReadFromJsonAsync<SearchAnswer>(cancellationToken);
        answer.ShouldNotBeNull();
        return new Search(response.StatusCode, body, answer.Passages);
    }

    private static Uri SearchUri(
        string question,
        int? count)
    {
        var query = $"question={Uri.EscapeDataString(question)}";
        if (count is not null)
        {
            query += $"&count={count}";
        }

        return new Uri($"/editorial/course-content/search?{query}", UriKind.Relative);
    }

    private sealed record Search(
        HttpStatusCode Status,
        string Body,
        IReadOnlyList<FoundPassage> Passages);

    private sealed record SearchAnswer(IReadOnlyList<FoundPassage> Passages);

    private sealed record FoundPassage(
        Guid CourseId,
        Guid CourseVersionId,
        Guid ChapterId,
        string CourseTitle,
        string ChapterTitle,
        string Text);
}

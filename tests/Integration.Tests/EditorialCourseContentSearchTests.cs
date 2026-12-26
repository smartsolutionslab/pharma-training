using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Queries.SearchCourseContent;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Infrastructure.Persistence;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The search of published course content through the edge (#616 D8): any signed-in user, <c>visitor</c> without a
/// role included, finds a published version's text chapter by a word only it holds, once Editorial's local request has
/// indexed it; a draft's text is never found; after the version is retired its word is no longer found. A PDF chapter's
/// extracted text is never found, not even from a passage indexed before #677, and a republish removes such a passage
/// from the index. Without a token the edge answers 401, and a count above eight is a 400 with the module's code. The
/// run gives Editorial the fixture's embeddings stand-in (D9), which embeds by word hashes, so a question of one word
/// is near the passages that hold it, but not always nearest (#779): each word adds to the one of
/// <see cref="VectorTables.Dimensions"/> dimensions its hash picks, so another course's passage of fewer words that
/// holds another word of that dimension lies nearer. The run's other courses hold such words by chance; each test
/// indexes such a rival on purpose, before its own passage, and finds its own among the <see cref="Breadth"/> nearest
/// by its words, keys or ids, never by its place at the top.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialCourseContentSearchTests(AspireFixture aspire)
{
    /// <summary>How many words <see cref="TwinOfAsync"/> tries, where one in a dimension's count is a twin.</summary>
    private const int TwinAttempts = 100 * VectorTables.Dimensions;

    /// <summary>
    /// How many passages every search here asks for, through the edge or of the raw index: the most a search answers,
    /// so a test's own passage is among them even when other courses' passages lie nearer (#779).
    /// </summary>
    private const int Breadth = SearchCourseContent.MaximumCount;

    /// <summary>How many words <see cref="WordAsync"/> tries; about one in two hundred shares a dimension.</summary>
    private const int WordAttempts = 100;

    /// <summary>
    /// The passage every course of the run holds: <see cref="EditorialWorkflow.ReadyToSubmitAsync"/> gives each one
    /// its chapter, under a header of the course's title (the stem and a Guid) and the chapter's title. A searched word
    /// that shares a dimension with one of its words lies nearer to that short passage of every published course than
    /// to the test's own longer one, so the run's published courses alone could fill all <see cref="Breadth"/> places.
    /// </summary>
    private const string EveryCoursesPassage =
        $"{CourseTitleStem} — {ChapterTitle}\n\n{ChapterText}";

    private static readonly TimeSpan Within = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    /// <summary>A republish indexes every published course of the run again, one local request per course.</summary>
    private static readonly TimeSpan RepublishWithin = TimeSpan.FromMinutes(2);

    private static readonly Uri Republish = new("/editorial/course-versions/republish", UriKind.Relative);

    [Fact]
    public async Task A_published_chapter_is_found_its_draft_never_and_after_retiring_no_longer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var visitor = await aspire.CreateHostClientAsync("visitor");
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        var publishedWord = await WordAsync("Desinfektionsplan", cancellationToken);
        var draftWord = await WordAsync("Entwurfsnotiz", cancellationToken);
        await using var rival = new PublishedRival(editor);
        await rival.PublishAsync(publisher, visitor, generator, publishedWord, cancellationToken);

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
        var own = found.Passages
            .Where(passage => passage.Text.Contains(publishedWord, StringComparison.Ordinal))
            .ShouldHaveSingleItem("one passage holds the word asked, wherever another course's passage ranks");
        own.CourseId.ShouldBe(draft.CourseId);
        own.CourseVersionId.ShouldBe(draft.Id);
        own.ChapterId.ShouldBe(chapter);
        own.ChapterTitle.ShouldBe("Flächendesinfektion");
        own.CourseTitle.ShouldStartWith("Hygiene ");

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

    /// <summary>
    /// #677: a PDF's extracted text is not for every caller, so a search never serves it, not even from a passage
    /// the index held before the change: the test indexes one itself, under the PDF chapter's key, as the publish
    /// stored it.
    /// </summary>
    [Fact]
    public async Task A_visitor_never_finds_a_word_only_a_pdf_passage_already_in_the_index_holds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var visitor = await aspire.CreateHostClientAsync("visitor");
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        await using var dataSource = VectorTables.DataSource(connectionString);
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        var raw = new ModuleVectorIndex<EditorialDbContext>(() => dataSource, generator);
        await using var rivals = new Rivals(raw, generator);

        var indexed = await PublishedWithAnIndexedPdfPassageAsync(
            editor,
            publisher,
            visitor,
            raw,
            rivals,
            cancellationToken);

        var search = await SearchAsync(visitor, indexed.PdfWord, cancellationToken);
        search.Status.ShouldBe(HttpStatusCode.OK, search.Body);
        search.Passages.ShouldNotContain(
            hit => hit.Text.Contains(indexed.PdfWord, StringComparison.Ordinal) || hit.ChapterId == indexed.PdfChapter,
            "a PDF chapter's extracted text is never served, not even from a passage indexed before");
    }

    /// <summary>
    /// #677's rollout: a republish indexes every published course again, and the course's passages are then its
    /// text chapters' alone, so a PDF passage indexed before the change is gone from the index itself, not only from
    /// a search.
    /// </summary>
    [Fact]
    public async Task A_republish_removes_a_pdf_passage_indexed_before_and_keeps_the_text_chapters_passage()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var visitor = await aspire.CreateHostClientAsync("visitor");
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        await using var dataSource = VectorTables.DataSource(connectionString);
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        var raw = new ModuleVectorIndex<EditorialDbContext>(() => dataSource, generator);
        await using var rivals = new Rivals(raw, generator);
        var indexed = await PublishedWithAnIndexedPdfPassageAsync(
            editor,
            publisher,
            visitor,
            raw,
            rivals,
            cancellationToken);

        using (var republished = await editor.PostAsync(Republish, null, cancellationToken))
        {
            republished.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                $"POST {Republish} answered {(int)republished.StatusCode} {await republished.Content.ReadAsStringAsync(cancellationToken)}");
        }

        var remaining = await Eventually.UntilAsync(
            token => raw.SearchAsync(indexed.PdfWord, Breadth, token),
            passages => passages.All(passage => passage.Key != indexed.PdfKey),
            RepublishWithin,
            Interval,
            cancellationToken);
        remaining.Select(passage => passage.Key).ShouldNotContain(
            indexed.PdfKey,
            "the republish indexed the course again without its PDF chapter's passage");
        var draft = indexed.Draft;
        var textChapter = $"course/{draft.CourseId:N}/version/{draft.Id:N}/chapter/{indexed.TextChapter:N}/";
        var kept = await raw.SearchAsync(indexed.TextWord, Breadth, cancellationToken);
        kept.Select(passage => passage.Key).ShouldContain(
            key => key.StartsWith(textChapter, StringComparison.Ordinal),
            "the republish indexed the course again with its text chapter's passage");
        var found = await SearchAsync(visitor, indexed.TextWord, cancellationToken);
        Holds(found, indexed.TextWord).ShouldBeTrue($"the visitor still finds the text chapter's word: {found.Body}");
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

    /// <summary>
    /// A new course's first version with a text chapter holding one word and a PDF chapter whose page holds another,
    /// published and indexed by Editorial's own request (the visitor finds the text chapter's word). Then the index is
    /// made to hold what it held before #677, through the building block and never by SQL: a passage of the PDF
    /// chapter's text under the chapter's key, with the header the publish gave it. A search of the raw index for the
    /// PDF's word finds that passage among the <see cref="Breadth"/> nearest, as many as the visitor's search of the
    /// word through the edge is given, so the test cannot pass for want of one. The page's line has 53 letters
    /// besides the word's hex digits, at least the 50 Editorial needs to keep a PDF's text at all, and the version read
    /// back shows the chapter's text extracted whole, so the test cannot pass for want of a PDF text either. Before
    /// any of it, the index holds a rival for each of the two words, nearer to it than the course's own passage (#779).
    /// </summary>
    private static async Task<IndexedPdfPassage> PublishedWithAnIndexedPdfPassageAsync(
        HttpClient editor,
        HttpClient publisher,
        HttpClient visitor,
        ModuleVectorIndex<EditorialDbContext> raw,
        Rivals rivals,
        CancellationToken cancellationToken)
    {
        var textWord = await WordAsync("Handregel", cancellationToken);
        var pdfWord = await WordAsync("Lagerregel", cancellationToken);
        var pdfLine = $"Lagerung nach {pdfWord} getrennt von anderen Arzneimitteln.";
        await rivals.IndexAsync(textWord, cancellationToken);
        await rivals.IndexAsync(pdfWord, cancellationToken);

        var draft = await ReadyToSubmitAsync(editor, cancellationToken);
        var text = await AddTextChapterAsync(
            editor,
            draft.Id,
            "Flächendesinfektion",
            $"Er heißt {textWord} und gilt täglich.",
            cancellationToken);
        var pdf = await AddPdfChapterAsync(editor, draft.Id, EditorialPdfs.WithText(pdfLine), cancellationToken);
        (await PdfTextOfAsync(editor, draft.Id, pdf, cancellationToken)).ShouldBe(
            "Complete",
            "Editorial extracted the PDF chapter's text whole, the text a publish before #677 indexed");
        await SubmitAsync(editor, draft.Id, cancellationToken);
        await ApproveAllAsync(editor, draft.Id, cancellationToken);
        await PublishAsync(publisher, draft.Id, cancellationToken);

        var found = await Eventually.UntilAsync(
            token => SearchAsync(visitor, textWord, token),
            search => Holds(search, textWord),
            Within,
            Interval,
            cancellationToken);
        found.Status.ShouldBe(HttpStatusCode.OK, found.Body);
        var courseTitle = found.Passages
            .Where(hit => hit.Text.Contains(textWord, StringComparison.Ordinal))
            .ShouldHaveSingleItem()
            .CourseTitle;

        var pdfKey = $"course/{draft.CourseId:N}/version/{draft.Id:N}/chapter/{pdf:N}/1";
        await raw.IndexAsync(pdfKey, $"{courseTitle} — Merkblatt\n\n{pdfLine}", cancellationToken);
        (await raw.SearchAsync(pdfWord, Breadth, cancellationToken)).Select(passage => passage.Key).ShouldContain(
            pdfKey,
            "the index holds the PDF chapter's passage the test asks about, among those a search of its word is given");
        return new IndexedPdfPassage(draft, text, pdf, pdfKey, textWord, pdfWord);
    }

    /// <summary>
    /// A word the stand-in model cannot tell from <paramref name="word"/> (#779): <see cref="FakeEmbeddingGenerator"/>
    /// adds each word to the one of <see cref="VectorTables.Dimensions"/> dimensions its hash picks, so another word
    /// whose hash picks the same embeds to the very same vector. It never holds the word itself.
    /// </summary>
    private static async Task<string> TwinOfAsync(
        FakeEmbeddingGenerator generator,
        string word,
        CancellationToken cancellationToken)
    {
        var vector = await generator.GenerateVectorAsync(word, cancellationToken: cancellationToken);
        for (var attempt = 0; attempt < TwinAttempts; attempt++)
        {
            var candidate = $"Zwilling{Guid.CreateVersion7():N}";
            var embedded = await generator.GenerateVectorAsync(candidate, cancellationToken: cancellationToken);
            if (embedded.Span.SequenceEqual(vector.Span)) return candidate;
        }

        throw new InvalidOperationException($"None of {TwinAttempts} words embeds as {word} does.");
    }

    /// <summary>
    /// A word to search for, the stem and a Guid, that shares no dimension of <see cref="FakeEmbeddingGenerator"/>
    /// with <see cref="EveryCoursesPassage"/>, so the passage every course holds never lies nearer to it than the
    /// test's own passage (#779). Other courses' passages that hold another word of its dimension still may: each test
    /// indexes such a rival on purpose and finds its own passage among the <see cref="Breadth"/> nearest.
    /// </summary>
    private static async Task<string> WordAsync(
        string stem,
        CancellationToken cancellationToken)
    {
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        var shared = await generator.GenerateVectorAsync(EveryCoursesPassage, cancellationToken: cancellationToken);
        for (var attempt = 0; attempt < WordAttempts; attempt++)
        {
            var candidate = $"{stem}{Guid.CreateVersion7():N}";
            var embedded = await generator.GenerateVectorAsync(candidate, cancellationToken: cancellationToken);
            if (!SharesADimension(embedded.Span, shared.Span)) return candidate;
        }

        throw new InvalidOperationException($"All {WordAttempts} words share a dimension with every course's passage.");
    }

    private static bool SharesADimension(
        ReadOnlySpan<float> first,
        ReadOnlySpan<float> second)
    {
        for (var dimension = 0; dimension < first.Length; dimension++)
        {
            if (first[dimension] != 0 && second[dimension] != 0) return true;
        }

        return false;
    }

    /// <summary>
    /// A rival's text: the twin three times, so the rival's passage stays nearer than the test's own even when one or
    /// two other words of the test's passage share the twin's dimension too.
    /// </summary>
    private static string RivalText(string twin) => $"{twin} {twin} {twin}";

    /// <summary>
    /// What the version, read back through the edge, says of its chapter's PDF text: <c>Complete</c>, <c>Truncated</c>
    /// or <c>NoText</c>.
    /// </summary>
    private static async Task<string?> PdfTextOfAsync(
        HttpClient editor,
        Guid version,
        Guid chapter,
        CancellationToken cancellationToken)
    {
        var uri = new Uri($"/editorial/course-versions/{version}", UriKind.Relative);
        using var response = await editor.GetAsync(uri, cancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"GET {uri} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        var read = await response.Content.ReadFromJsonAsync<VersionChapters>(cancellationToken);
        read.ShouldNotBeNull();
        return read.Chapters.Single(candidate => candidate.Id == chapter).PdfText;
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
        using var response = await client.GetAsync(SearchUri(question, Breadth), cancellationToken);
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

    /// <summary>
    /// #779: another course, published and indexed before the test's own, whose text chapter's passage lies nearer to a
    /// word of the test than a passage that merely holds the word, as one of the run's other courses may. Disposing
    /// retires it, whatever the test came to, so no later search of the run meets it.
    /// </summary>
    private sealed class PublishedRival(HttpClient editor) : IAsyncDisposable
    {
        /// <summary>The rival's version, once it is published: the one disposing retires.</summary>
        private Guid? version;

        /// <summary>Publishes a course whose chapter holds a twin of the word, and waits until it is found.</summary>
        public async Task PublishAsync(
            HttpClient publisher,
            HttpClient visitor,
            FakeEmbeddingGenerator generator,
            string word,
            CancellationToken cancellationToken)
        {
            var twin = await TwinOfAsync(generator, word, cancellationToken);
            var draft = await ReadyToSubmitAsync(editor, cancellationToken);
            await AddTextChapterAsync(editor, draft.Id, "Aushang", RivalText(twin), cancellationToken);
            await SubmitAsync(editor, draft.Id, cancellationToken);
            await ApproveAllAsync(editor, draft.Id, cancellationToken);
            await EditorialWorkflow.PublishAsync(publisher, draft.Id, cancellationToken);
            version = draft.Id;

            var found = await Eventually.UntilAsync(
                token => SearchAsync(visitor, twin, token),
                search => Holds(search, twin),
                Within,
                Interval,
                cancellationToken);
            Holds(found, twin).ShouldBeTrue($"the visitor finds the rival's passage: {found.Body}");
        }

        /// <summary>Retires the rival, if it was published, without the test's token, which may be cancelled.</summary>
        public async ValueTask DisposeAsync()
        {
            if (version is not Guid published) return;

            using var retired = await StepAsync(editor, published, "retire", CancellationToken.None);
            var body = await retired.Content.ReadAsStringAsync(CancellationToken.None);
            retired.StatusCode.ShouldBe(HttpStatusCode.OK, $"the rival {published} was not retired: {body}");
        }
    }

    /// <summary>
    /// #779: passages of other courses in the raw index, each nearer to a word of the test than the test's own passage,
    /// under a key of a course nobody published, so a search never serves one. Disposing removes them, so no other test
    /// meets them.
    /// </summary>
    private sealed class Rivals(
        ModuleVectorIndex<EditorialDbContext> raw,
        FakeEmbeddingGenerator generator) : IAsyncDisposable
    {
        private readonly List<string> keys = [];

        /// <summary>Indexes a passage holding a twin of the word, as the publish of another course would.</summary>
        public async Task IndexAsync(
            string word,
            CancellationToken cancellationToken)
        {
            var twin = await TwinOfAsync(generator, word, cancellationToken);
            var (course, version, chapter) = (Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
            var key = $"course/{course:N}/version/{version:N}/chapter/{chapter:N}/1";
            keys.Add(key);
            await raw.IndexAsync(
                key,
                $"Hygiene {Guid.CreateVersion7()} — Aushang\n\n{RivalText(twin)}",
                cancellationToken);
        }

        public async ValueTask DisposeAsync()
        {
            foreach (var key in keys)
            {
                await raw.RemoveAsync(key, CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// A published version whose text chapter holds <paramref name="TextWord"/> and whose PDF chapter's passage, holding
    /// <paramref name="PdfWord"/>, the index holds under <paramref name="PdfKey"/> as it did before #677.
    /// </summary>
    private sealed record IndexedPdfPassage(
        WorkflowDraft Draft,
        Guid TextChapter,
        Guid PdfChapter,
        string PdfKey,
        string TextWord,
        string PdfWord);

    private sealed record VersionChapters(IReadOnlyList<ChapterView> Chapters);

    private sealed record ChapterView(
        Guid Id,
        string? PdfText);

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

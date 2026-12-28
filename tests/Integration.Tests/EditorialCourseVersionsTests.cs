using System.Net;
using System.Net.Http.Json;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialDatabase;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// An editor creates a course and edits the Markdown chapters of its first version through the edge: every change is
/// read back in order, the inbox lists versions by status, and a published version refuses every chapter change.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Editorial")]
public class EditorialCourseVersionsTests(AspireFixture aspire)
{
    /// <summary>A well-formed id, of nothing: the malformed one beside it is what a request is refused for.</summary>
    private const string Known = "019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70";

    /// <summary>A question's body, whole, so only the id is wrong.</summary>
    private const string Question = """{"chapterId":"019ab0c4-6f3e-7d21-9c4b-2e5f8a1d3b70","text":"Wann?","type":"SingleChoice","options":[]}""";

    private static readonly Uri Courses = new("/editorial/courses", UriKind.Relative);

    [Fact]
    public async Task A_created_course_is_read_back_as_its_first_draft_without_chapters()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var title = $"Hygiene {Guid.CreateVersion7()}";

        using var created = await client.PostAsJsonAsync(Courses, new { title }, cancellationToken);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var id = await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        created.Headers.Location.ShouldBe(new Uri($"/editorial/course-versions/{id}", UriKind.Relative));
        var version = await ReadAsync(client, id, cancellationToken);
        version.Id.ShouldBe(id);
        version.CourseId.ShouldNotBe(Guid.Empty);
        version.Number.ShouldBe(1);
        version.Title.ShouldBe(title);
        version.Status.ShouldBe("Draft");
        version.Chapters.ShouldBeEmpty();
    }

    [Fact]
    public async Task Chapters_are_added_replaced_reordered_and_removed_and_read_back_in_their_order()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);

        using var addedA = await client.PostAsJsonAsync(
            Chapters(id),
            new { title = "Händehygiene", text = "# Hände\n\nVor und nach …" },
            cancellationToken);
        addedA.StatusCode.ShouldBe(HttpStatusCode.Created);
        addedA.Headers.Location.ShouldBe(new Uri($"/editorial/course-versions/{id}", UriKind.Relative));
        var a = await addedA.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        var b = await AddChapterAsync(client, id, "Flächendesinfektion", "Wischen, nicht sprühen.", cancellationToken);
        IReadOnlyList<ChapterView> expected =
        [
            new ChapterView(a, 1, "Händehygiene", "Text", "# Hände\n\nVor und nach …"),
            new ChapterView(b, 2, "Flächendesinfektion", "Text", "Wischen, nicht sprühen."),
        ];
        (await ReadAsync(client, id, cancellationToken)).Chapters.ShouldBe(expected);

        using var replaced = await client.PutAsJsonAsync(
            Chapter(id, a),
            new { title = "Händehygiene, überarbeitet", text = "**Neu:** vor und nach …" },
            cancellationToken);
        replaced.StatusCode.ShouldBe(HttpStatusCode.OK);
        IReadOnlyList<ChapterView> expectedChapterViews =
        [
            new ChapterView(a, 1, "Händehygiene, überarbeitet", "Text", "**Neu:** vor und nach …"),
            new ChapterView(b, 2, "Flächendesinfektion", "Text", "Wischen, nicht sprühen."),
        ];
        (await ReadAsync(client, id, cancellationToken)).Chapters.ShouldBe(expectedChapterViews);

        var body = new { chapters = new[] { b, a } };
        using var reordered = await client.PutAsJsonAsync(Order(id), body, cancellationToken);
        reordered.StatusCode.ShouldBe(HttpStatusCode.OK);
        IReadOnlyList<ChapterView> chapterViews =
        [
            new ChapterView(b, 1, "Flächendesinfektion", "Text", "Wischen, nicht sprühen."),
            new ChapterView(a, 2, "Händehygiene, überarbeitet", "Text", "**Neu:** vor und nach …"),
        ];
        (await ReadAsync(client, id, cancellationToken)).Chapters.ShouldBe(chapterViews);

        using var removed = await client.DeleteAsync(Chapter(id, a), cancellationToken);
        removed.StatusCode.ShouldBe(HttpStatusCode.OK);
        IReadOnlyList<ChapterView> otherChapterViews =
        [
            new ChapterView(b, 1, "Flächendesinfektion", "Text", "Wischen, nicht sprühen."),
        ];
        (await ReadAsync(client, id, cancellationToken)).Chapters.ShouldBe(otherChapterViews);
    }

    [Fact]
    public async Task A_draft_is_listed_among_the_drafts_a_page_at_a_time_and_not_among_the_published()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var title = $"Hygiene {Guid.CreateVersion7()}";
        var id = await CreateAsync(client, title, cancellationToken);

        // The fixture's database is shared by every test of the run, so the new draft may sort past the first page
        // (by title, and a newer Guid sorts later): every page is read, as a client would.
        var drafts = await ListAllAsync(client, "Draft", cancellationToken);
        var published = await ListAllAsync(client, "Published", cancellationToken);
        var firstPage = await ListAsync(client, "status=Draft&page=1&pageSize=100", cancellationToken);
        var onePerPage = await ListAsync(client, "status=Draft&page=1&pageSize=1", cancellationToken);

        var listed = drafts.Where(version => version.Id == id).ShouldHaveSingleItem();
        listed.ShouldBe(new Summary(id, listed.CourseId, 1, title, "Draft"));
        firstPage.PageSize.ShouldBe(100);
        drafts.ShouldAllBe(version => version.Status == "Draft");
        published.ShouldNotContain(version => version.Id == id);
        published.ShouldAllBe(version => version.Status == "Published");
        onePerPage.Items.Count.ShouldBe(1);
        onePerPage.PageSize.ShouldBe(1);
        onePerPage.TotalCount.ShouldBeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public async Task A_published_version_refuses_every_chapter_change_and_stays_as_it_was()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var title = $"Hygiene {Guid.CreateVersion7()}";
        var id = await CreateAsync(client, title, cancellationToken);
        var chapter = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
        await SeedPublishedAsync(await EditorialConnectionStringAsync(cancellationToken), id, cancellationToken);
        var before = await ReadAsync(client, id, cancellationToken);
        before.Status.ShouldBe("Published");

        using var added = await client.PostAsJsonAsync(
            Chapters(id),
            new { title = "Neu", text = "Neu." },
            cancellationToken);
        using var replaced = await client.PutAsJsonAsync(
            Chapter(id, chapter),
            new { title = "Neu", text = "Neu." },
            cancellationToken);
        var body = new { chapters = new[] { chapter } };
        using var reordered = await client.PutAsJsonAsync(Order(id), body, cancellationToken);
        using var removed = await client.DeleteAsync(Chapter(id, chapter), cancellationToken);

        foreach (var refused in new[] { added, replaced, reordered, removed })
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.not-a-draft");
        }

        var after = await ReadAsync(client, id, cancellationToken);
        after.Title.ShouldBe(before.Title);
        after.Status.ShouldBe("Published");
        IReadOnlyList<ChapterView> expected = [new ChapterView(chapter, 1, "Händehygiene", "Text", "Vor und nach …")];
        after.Chapters.ShouldBe(expected);
        var published = await ListAsync(client, "status=Published&page=1&pageSize=100", cancellationToken);
        published.Items.ShouldContain(new Summary(id, before.CourseId, 1, title, "Published"));
    }

    [Fact]
    public async Task A_blank_course_title_is_refused_as_the_callers_mistake()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");

        using var refused = await client.PostAsJsonAsync(Courses, new { title = "  " }, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.invalid-course-title");
    }

    [Fact]
    public async Task A_chapter_without_a_title_or_text_or_an_order_without_chapters_is_refused_as_the_callers_mistake()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);

        using var untitled = await client.PostAsJsonAsync(
            Chapters(id),
            new { title = " ", text = "Vor und nach …" },
            cancellationToken);
        using var empty = await client.PostAsJsonAsync(
            Chapters(id),
            new { title = "Händehygiene", text = " " },
            cancellationToken);
        using var unordered = await client.PutAsJsonAsync(Order(id), new { }, cancellationToken);

        untitled.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(untitled, cancellationToken)).ShouldBe("editorial.invalid-chapter-title");
        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(empty, cancellationToken)).ShouldBe("editorial.invalid-chapter-text");
        unordered.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(unordered, cancellationToken)).ShouldBe("editorial.invalid-chapter-order");
        (await ReadAsync(client, id, cancellationToken)).Chapters.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_version_or_chapter_is_not_found_and_an_empty_version_id_is_invalid_input()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);

        using var unknownVersion = await client.GetAsync(Version(Guid.CreateVersion7()), cancellationToken);
        using var emptyVersion = await client.GetAsync(Version(Guid.Empty), cancellationToken);
        using var unknownChapter = await client.PutAsJsonAsync(
            Chapter(id, Guid.CreateVersion7()),
            new { title = "Neu", text = "Neu." },
            cancellationToken);
        using var removedStranger = await client.DeleteAsync(Chapter(id, Guid.CreateVersion7()), cancellationToken);

        unknownVersion.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOfAsync(unknownVersion, cancellationToken)).ShouldBe("editorial.course-version-not-found");
        emptyVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(emptyVersion, cancellationToken)).ShouldBe("invalid-argument");
        unknownChapter.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOfAsync(unknownChapter, cancellationToken)).ShouldBe("editorial.chapter-not-found");
        removedStranger.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeOfAsync(removedStranger, cancellationToken)).ShouldBe("editorial.chapter-not-found");
    }

    [Fact]
    public async Task An_empty_version_or_chapter_id_on_a_chapter_route_is_invalid_input()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
        var chapter = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);

        using var addedToNone = await client.PostAsJsonAsync(
            Chapters(Guid.Empty),
            new { title = "Neu", text = "Neu." },
            cancellationToken);
        using var replacedInNone = await client.PutAsJsonAsync(
            Chapter(Guid.Empty, chapter),
            new { title = "Neu", text = "Neu." },
            cancellationToken);
        using var removedFromNone = await client.DeleteAsync(Chapter(Guid.Empty, chapter), cancellationToken);
        var body = new { chapters = new[] { chapter } };
        using var orderedInNone = await client.PutAsJsonAsync(Order(Guid.Empty), body, cancellationToken);
        using var replacedNone = await client.PutAsJsonAsync(
            Chapter(id, Guid.Empty),
            new { title = "Neu", text = "Neu." },
            cancellationToken);
        using var removedNone = await client.DeleteAsync(Chapter(id, Guid.Empty), cancellationToken);

        HttpResponseMessage[] refused =
        [
            addedToNone,
            replacedInNone,
            removedFromNone,
            orderedInNone,
            replacedNone,
            removedNone,
        ];
        foreach (var response in refused)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{response.RequestMessage?.RequestUri}");
            (await CodeOfAsync(response, cancellationToken)).ShouldBe("invalid-argument");
        }

        (await ReadAsync(client, id, cancellationToken)).Chapters.Select(read => read.Id).ShouldBe([chapter]);
    }

    /// <summary>
    /// Every route that names a version, a chapter or a question, with one of its ids no Guid at all: the id is refused as
    /// it is bound, like the empty Guid, before anything is loaded.
    /// </summary>
    public static TheoryData<string, string, string?> RoutesWithAMalformedId => new()
    {
        { "GET", "/editorial/course-versions/not-a-guid", null },
        { "GET", "/editorial/course-versions/not-a-guid/returns", null },
        { "POST", "/editorial/course-versions/not-a-guid/chapters", """{"title":"Neu","text":"Neu."}""" },
        { "PUT", $"/editorial/course-versions/not-a-guid/chapters/{Known}", """{"title":"Neu","text":"Neu."}""" },
        { "PUT", $"/editorial/course-versions/{Known}/chapters/not-a-guid", """{"title":"Neu","text":"Neu."}""" },
        { "DELETE", $"/editorial/course-versions/not-a-guid/chapters/{Known}", null },
        { "DELETE", $"/editorial/course-versions/{Known}/chapters/not-a-guid", null },
        { "PUT", "/editorial/course-versions/not-a-guid/chapters/order", $$"""{"chapters":["{{Known}}"]}""" },
        { "POST", "/editorial/course-versions/not-a-guid/questions", Question },
        { "PUT", $"/editorial/course-versions/not-a-guid/questions/{Known}", Question },
        { "PUT", $"/editorial/course-versions/{Known}/questions/not-a-guid", Question },
        { "DELETE", $"/editorial/course-versions/not-a-guid/questions/{Known}", null },
        { "DELETE", $"/editorial/course-versions/{Known}/questions/not-a-guid", null },
        { "POST", $"/editorial/course-versions/not-a-guid/questions/{Known}/approve", null },
        { "POST", $"/editorial/course-versions/{Known}/questions/not-a-guid/approve", null },
        { "POST", "/editorial/course-versions/not-a-guid/submit", null },
        { "POST", "/editorial/course-versions/not-a-guid/return", """{"reason":"Bitte prüfen."}""" },
        { "POST", "/editorial/course-versions/not-a-guid/publish", null },
        { "POST", "/editorial/course-versions/not-a-guid/retire", null },
        { "POST", "/editorial/course-versions/not-a-guid/next", null },
        { "PUT", "/editorial/course-versions/not-a-guid/blueprint", """{"questions":12,"passingScorePercent":75,"validityMonths":24}""" },
        { "PUT", "/editorial/course-versions/not-a-guid/description", """{"description":"Hygiene."}""" },
        { "POST", "/editorial/course-versions/not-a-guid/uploads", """{"kind":"Pdf"}""" },
        { "POST", "/editorial/course-versions/not-a-guid/thumbnail-uploads", """{"type":"Png"}""" },
        { "PUT", "/editorial/course-versions/not-a-guid/thumbnail", """{"file":"x.png"}""" },
        { "DELETE", "/editorial/course-versions/not-a-guid/thumbnail", null },
        { "POST", "/editorial/course-versions/not-a-guid/test-draft", null },
        { "POST", "/editorial/course-versions/not-a-guid/content-review", null },
    };

    [Theory]
    [MemberData(nameof(RoutesWithAMalformedId))]
    public async Task An_id_that_is_no_guid_is_invalid_input(
        string method,
        string path,
        string? body)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative));
        if (body is not null)
        {
            request.Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(request, cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, $"{method} {path}");
        (await CodeOfAsync(response, cancellationToken)).ShouldBe("invalid-argument", $"{method} {path}");
    }

    [Fact]
    public async Task An_order_that_misses_a_chapter_is_a_conflict()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
        var a = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
        var b = await AddChapterAsync(client, id, "Flächendesinfektion", "Wischen.", cancellationToken);

        var body = new { chapters = new[] { b } };
        using var refused = await client.PutAsJsonAsync(Order(id), body, cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.order-does-not-match");
        (await ReadAsync(client, id, cancellationToken)).Chapters.Select(chapter => chapter.Id).ShouldBe([a, b]);
    }

    [Fact]
    public async Task A_status_that_is_none_is_refused_as_the_callers_mistake()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");

        using var refused = await client.GetAsync(
            new Uri("/editorial/course-versions?status=7", UriKind.Relative),
            cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.invalid-status");
    }

    [Theory]
    [InlineData("InReview,Published")]
    [InlineData("Draft,Published")]
    public async Task A_list_of_statuses_is_refused_rather_than_read_as_another_status(string statuses)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");

        using var refused = await client.GetAsync(
            new Uri($"/editorial/course-versions?status={statuses}", UriKind.Relative),
            cancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeOfAsync(refused, cancellationToken)).ShouldBe("editorial.invalid-status");
    }

    [Fact]
    public async Task Of_two_concurrent_removals_of_one_chapter_one_succeeds_and_the_other_is_told_the_version_changed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
        var chapter = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
        var connectionString = await EditorialConnectionStringAsync(cancellationToken);

        HttpResponseMessage[] responses;
        await using (var gate = await LockVersionAsync(connectionString, id, cancellationToken))
        {
            var first = client.DeleteAsync(Chapter(id, chapter), cancellationToken);
            var second = client.DeleteAsync(Chapter(id, chapter), cancellationToken);
            await WaitUntilBlockedAsync(connectionString, gate, 2, cancellationToken);
            await gate.CommitAsync(cancellationToken);
            responses = await Task.WhenAll(first, second);
        }

        try
        {
            responses.Select(response => response.StatusCode).ShouldBe(
                [HttpStatusCode.OK, HttpStatusCode.Conflict],
                ignoreOrder: true);
            var lost = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            (await CodeOfAsync(lost, cancellationToken)).ShouldBe("editorial.course-version-changed");
            (await ReadAsync(client, id, cancellationToken)).Chapters.ShouldBeEmpty();
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task Of_two_concurrent_additions_to_one_version_one_is_created_and_the_other_is_told_the_version_changed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
        var existing = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
        var connectionString = await EditorialConnectionStringAsync(cancellationToken);

        HttpResponseMessage[] responses;
        await using (var gate = await LockVersionAsync(connectionString, id, cancellationToken))
        {
            var first = client.PostAsJsonAsync(
                Chapters(id),
                new { title = "Flächendesinfektion", text = "Wischen." },
                cancellationToken);
            var second = client.PostAsJsonAsync(
                Chapters(id),
                new { title = "Instrumente", text = "Aufbereiten." },
                cancellationToken);
            await WaitUntilBlockedAsync(connectionString, gate, 2, cancellationToken);
            await gate.CommitAsync(cancellationToken);
            responses = await Task.WhenAll(first, second);
        }

        try
        {
            responses.Select(response => response.StatusCode).ShouldBe(
                [HttpStatusCode.Created, HttpStatusCode.Conflict],
                ignoreOrder: true);
            var lost = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
            (await CodeOfAsync(lost, cancellationToken)).ShouldBe("editorial.course-version-changed");
            var won = responses.Single(response => response.StatusCode == HttpStatusCode.Created);
            var added = await won.Content.ReadFromJsonAsync<Guid>(cancellationToken);
            var chapters = (await ReadAsync(client, id, cancellationToken)).Chapters;
            chapters.Select(chapter => chapter.Id).ShouldBe([existing, added]);
            chapters.Select(chapter => chapter.Position).ShouldBe([1, 2]);
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task Of_a_removal_and_a_replacement_of_one_chapter_at_once_one_succeeds_and_the_other_is_told_the_version_changed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
        var chapter = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
        var connectionString = await EditorialConnectionStringAsync(cancellationToken);

        HttpResponseMessage[] responses;
        await using (var gate = await LockVersionAsync(connectionString, id, cancellationToken))
        {
            var removed = client.DeleteAsync(Chapter(id, chapter), cancellationToken);
            var replaced = client.PutAsJsonAsync(
                Chapter(id, chapter),
                new { title = "Händehygiene, überarbeitet", text = "Neu." },
                cancellationToken);
            await WaitUntilBlockedAsync(connectionString, gate, 2, cancellationToken);
            await gate.CommitAsync(cancellationToken);
            responses = await Task.WhenAll(removed, replaced);
        }

        try
        {
            await ShouldBeOneWonAndOneChangedAsync(responses, cancellationToken);
            var chapters = (await ReadAsync(client, id, cancellationToken)).Chapters;
            if (responses[0].StatusCode == HttpStatusCode.OK)
            {
                chapters.ShouldBeEmpty("the removal won, so the replacement must not have been saved");
            }
            else
            {
                IReadOnlyList<ChapterView> expected =
                [
                    new ChapterView(chapter, 1, "Händehygiene, überarbeitet", "Text", "Neu."),
                ];
                chapters.ShouldBe(expected, "the replacement won, so the removal must not have been saved");
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task Of_a_removal_and_an_order_at_once_one_succeeds_and_the_other_is_told_the_version_changed()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
        var a = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
        var b = await AddChapterAsync(client, id, "Flächendesinfektion", "Wischen.", cancellationToken);
        var c = await AddChapterAsync(client, id, "Instrumente", "Aufbereiten.", cancellationToken);
        var connectionString = await EditorialConnectionStringAsync(cancellationToken);

        // The removal writes only c's row and the order only a's and b's: no chapter row tells them apart, only the
        // version's row version does.
        HttpResponseMessage[] responses;
        await using (var gate = await LockVersionAsync(connectionString, id, cancellationToken))
        {
            var removed = client.DeleteAsync(Chapter(id, c), cancellationToken);
            var body = new { chapters = new[] { b, a, c } };
            var reordered = client.PutAsJsonAsync(Order(id), body, cancellationToken);
            await WaitUntilBlockedAsync(connectionString, gate, 2, cancellationToken);
            await gate.CommitAsync(cancellationToken);
            responses = await Task.WhenAll(removed, reordered);
        }

        try
        {
            await ShouldBeOneWonAndOneChangedAsync(responses, cancellationToken);
            var chapters = (await ReadAsync(client, id, cancellationToken)).Chapters.Select(chapter => chapter.Id);
            if (responses[0].StatusCode == HttpStatusCode.OK)
            {
                chapters.ShouldBe([a, b], "the removal won, so the order must not have been saved");
            }
            else
            {
                chapters.ShouldBe([b, a, c], "the order won, so the removal must not have been saved");
            }
        }
        finally
        {
            foreach (var response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task A_removal_and_an_order_that_write_the_chapters_in_opposite_orders_never_fail_the_server()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var connectionString = await EditorialConnectionStringAsync(cancellationToken);

        // Removing c3 of [c3, c1, c2] sends DELETE c3, UPDATE c1, UPDATE c2, then the version's UPDATE; the order
        // [c2, c3, c1] sends UPDATE c1, UPDATE c2, UPDATE c3, then the version's (EF Core writes a table's deletes
        // before its updates, and its updates by key; the chapters' keys ascend in the order they were added). That is
        // read from PostgreSQL's statement log, not assumed. So each takes c1 and c3 in the other's order, and the test
        // makes them meet every round instead of hoping they do. Holding both first rows and letting both go at once is
        // not enough: a row whose holder has ended is free to whoever gets there first, so the removal can write c1
        // before the order's woken backend takes it, finish, and leave the order to fail on its row version without a
        // deadlock. So the gate holds c2 alone, the order's second row and the last the removal would write:
        //   1. the order writes c1 and waits on c2, for the gate;
        //   2. the removal deletes c3 and waits on c1, for the order, and so behind the gate;
        //   3. the gate rolls back: the order writes c2 and waits on c3, for the removal, which waits for the order.
        // PostgreSQL then ends one of the two as a deadlock (40P01) every round, and the deadlock count rises each round.
        for (var round = 0; round < 2; round++)
        {
            var id = await CreateAsync(client, $"Hygiene {Guid.CreateVersion7()}", cancellationToken);
            var c1 = await AddChapterAsync(client, id, "Händehygiene", "Vor und nach …", cancellationToken);
            var c2 = await AddChapterAsync(client, id, "Flächendesinfektion", "Wischen.", cancellationToken);
            var c3 = await AddChapterAsync(client, id, "Instrumente", "Aufbereiten.", cancellationToken);
            var body = new { chapters = new[] { c3, c1, c2 } };
            using (var first = await client.PutAsJsonAsync(Order(id), body, cancellationToken))
            {
                first.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            var deadlocksBefore = await SettledDeadlocksAsync(connectionString, cancellationToken);
            HttpResponseMessage[] responses;
            await using (var gate = await LockChaptersAsync(connectionString, [c2], cancellationToken))
            {
                var payload = new { chapters = new[] { c2, c3, c1 } };
                var reordered = client.PutAsJsonAsync(Order(id), payload, cancellationToken);
                await WaitUntilBlockedAsync(connectionString, gate, 1, cancellationToken);
                var removed = client.DeleteAsync(Chapter(id, c3), cancellationToken);
                await WaitUntilBlockedAsync(connectionString, gate, 2, cancellationToken);
                await gate.RollbackAsync(cancellationToken);
                responses = await Task.WhenAll(removed, reordered);
            }

            try
            {
                // PostgreSQL ended the loser as a deadlock, not on a row version: it is told to try again.
                await ShouldBeOneWonAndOneRefusedAsync(responses, "editorial.concurrent-save", cancellationToken);
            }
            finally
            {
                foreach (var response in responses)
                {
                    response.Dispose();
                }
            }

            await ShouldHaveDeadlockedSinceAsync(connectionString, deadlocksBefore, cancellationToken);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"Round {round + 1}: {(int)responses[0].StatusCode} for the removal, {(int)responses[1].StatusCode} for the order; deadlocks {deadlocksBefore} -> {await DeadlocksAsync(connectionString, cancellationToken)}.");
        }
    }

    [Fact]
    public async Task A_page_size_above_the_maximum_is_refused()
    {
        using var client = await aspire.CreateHostClientAsync("editor");

        using var refused = await client.GetAsync(
            new Uri("/editorial/course-versions?pageSize=101", UriKind.Relative),
            TestContext.Current.CancellationToken);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static Uri Version(Guid id) => new($"/editorial/course-versions/{id}", UriKind.Relative);

    private static Uri Chapters(Guid id) => new($"/editorial/course-versions/{id}/chapters", UriKind.Relative);

    private static Uri Chapter(
        Guid id,
        Guid chapter) => new($"/editorial/course-versions/{id}/chapters/{chapter}", UriKind.Relative);

    private static Uri Order(Guid id) => new($"/editorial/course-versions/{id}/chapters/order", UriKind.Relative);

    private static async Task<Guid> CreateAsync(
        HttpClient client,
        string title,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(Courses, new { title }, cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<Guid> AddChapterAsync(
        HttpClient client,
        Guid id,
        string title,
        string text,
        CancellationToken cancellationToken)
    {
        using var added = await client.PostAsJsonAsync(Chapters(id), new { title, text }, cancellationToken);
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<CourseVersion> ReadAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(Version(id), cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var version = await response.Content.ReadFromJsonAsync<CourseVersion>(cancellationToken);
        version.ShouldNotBeNull();
        return version;
    }

    private static async Task<IReadOnlyList<Summary>> ListAllAsync(
        HttpClient client,
        string status,
        CancellationToken cancellationToken)
    {
        List<Summary> all = [];
        for (var page = 1; ; page++)
        {
            var listed = await ListAsync(client, $"status={status}&page={page}&pageSize=100", cancellationToken);
            all.AddRange(listed.Items);
            if (listed.Items.Count == 0 || all.Count >= listed.TotalCount) return all;
        }
    }

    private static async Task<SummaryPage> ListAsync(
        HttpClient client,
        string query,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(
            new Uri($"/editorial/course-versions?{query}", UriKind.Relative),
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await response.Content.ReadFromJsonAsync<SummaryPage>(cancellationToken);
        page.ShouldNotBeNull();
        return page;
    }

    private static async Task<string> CodeOfAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var problem = await response.Content.ReadFromJsonAsync<Problem>(cancellationToken);
        problem.ShouldNotBeNull();
        return problem.Code;
    }

    private static Task ShouldBeOneWonAndOneChangedAsync(
        HttpResponseMessage[] responses,
        CancellationToken cancellationToken) =>
        ShouldBeOneWonAndOneRefusedAsync(responses, "editorial.course-version-changed", cancellationToken);

    /// <summary>One request answered 200 and the other 409 with the given code.</summary>
    private static async Task ShouldBeOneWonAndOneRefusedAsync(
        HttpResponseMessage[] responses,
        string code,
        CancellationToken cancellationToken)
    {
        List<string> answers = [];
        foreach (var response in responses)
        {
            answers.Add($"{(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
        }

        responses.Select(response => response.StatusCode).ShouldBe(
            [HttpStatusCode.OK, HttpStatusCode.Conflict],
            ignoreOrder: true,
            string.Join(" | ", answers));
        var lost = responses.Single(response => response.StatusCode == HttpStatusCode.Conflict);
        (await CodeOfAsync(lost, cancellationToken)).ShouldBe(code, string.Join(" | ", answers));
    }

    private Task<string> EditorialConnectionStringAsync(CancellationToken cancellationToken) =>
        EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);

    private sealed record CourseVersion(
        Guid Id,
        Guid CourseId,
        int Number,
        string Title,
        string Status,
        IReadOnlyList<ChapterView> Chapters);

    private sealed record ChapterView(
        Guid Id,
        int Position,
        string Title,
        string Kind,
        string? Text);

    private sealed record Summary(
        Guid Id,
        Guid CourseId,
        int Number,
        string Title,
        string Status);

    private sealed record SummaryPage(
        IReadOnlyList<Summary> Items,
        int TotalCount,
        int Page,
        int PageSize);

    private sealed record Problem(string Code);
}

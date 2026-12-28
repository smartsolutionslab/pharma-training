using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The editorial workflow through the edge, as an editor walks it: a course whose first version is ready to submit
/// (a blueprint of one question, a text chapter and a single-choice question), then submit, approve and publish.
/// Every step asserts that the edge accepted it, naming the request when it did not.
/// </summary>
internal static class EditorialWorkflow
{
    /// <summary>
    /// The realm user who publishes in the run's tests. The run uses four eyes (ADR 0007, #246), which refuses the editor who
    /// submitted a version or approved its questions, and <c>editor-b</c> is kept for EditorialModelLimitsTests' model budget.
    /// </summary>
    public const string Publisher = "editor-c";

    /// <summary>The first word of each title <see cref="ReadyToSubmitAsync"/> gives a course; a Guid follows.</summary>
    public const string CourseTitleStem = "Hygiene";

    /// <summary>The title of the text chapter <see cref="AddChapterAsync"/> gives every course.</summary>
    public const string ChapterTitle = "Händehygiene";

    /// <summary>The text of the text chapter <see cref="AddChapterAsync"/> gives every course.</summary>
    public const string ChapterText = "Vor und nach …";

    /// <summary>
    /// The passage every course of the run holds: <see cref="ReadyToSubmitAsync"/> gives each one its chapter, under a
    /// header of the course's title (the stem and a Guid) and the chapter's title. A searched word that shares a
    /// dimension of the embeddings stand-in with one of its words lies nearer to that short passage of every published
    /// course than to a test's own longer one, so the run's published courses alone could fill a search's places.
    /// </summary>
    public const string EveryCoursesPassage = $"{CourseTitleStem} — {ChapterTitle}\n\n{ChapterText}";

    private static readonly Uri Courses = new("/editorial/courses", UriKind.Relative);

    /// <summary>Talks to the storage emulator directly, as the editor's browser does with a signed upload URL.</summary>
    private static readonly HttpClient Storage = new();

    /// <summary>
    /// A new course's first version: a draft with a description (#503: required to submit), one text chapter and one
    /// unapproved question, as many as its blueprint asks.
    /// </summary>
    public static async Task<WorkflowDraft> ReadyToSubmitAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        var id = await CreateCourseAsync(client, cancellationToken);
        await DescribeAsync(client, id, cancellationToken);
        using (var set = await client.PutAsJsonAsync(
            VersionPath(id, "blueprint"),
            new { questions = 1, passingScorePercent = 80, validityMonths = 12 },
            cancellationToken))
        {
            set.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                $"PUT {VersionPath(id, "blueprint")} answered {(int)set.StatusCode}.");
        }

        var chapter = await AddChapterAsync(client, id, cancellationToken);
        Guid question;
        using (var added = await client.PostAsJsonAsync(
            VersionPath(id, "questions"),
            SingleChoice(chapter),
            cancellationToken))
        {
            added.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                $"POST {VersionPath(id, "questions")} answered {(int)added.StatusCode}.");
            question = await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        }

        var version = await ReadAsync(client, id, cancellationToken);
        return new WorkflowDraft(id, version.CourseId, chapter, question);
    }

    /// <summary>
    /// A new course, titled <see cref="CourseTitleStem"/> and a Guid; answers the id of its first version, a draft without
    /// content.
    /// </summary>
    public static async Task<Guid> CreateCourseAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var created = await client.PostAsJsonAsync(
            Courses,
            new { title = $"{CourseTitleStem} {Guid.CreateVersion7()}" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, $"POST {Courses} answered {(int)created.StatusCode}.");
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    /// <summary>
    /// A word to search for, the stem and a Guid, that shares no dimension of the embeddings stand-in with
    /// <see cref="EveryCoursesPassage"/>, so the passage every course holds never lies nearer to it than the test's own
    /// passage (#779, #789). Another course's passage that holds another word of its dimension still may.
    /// </summary>
    public static string SearchWord(string stem)
    {
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        return generator.WordApartFrom(stem, EveryCoursesPassage);
    }

    /// <summary>Adds a Markdown chapter to the version and answers its id.</summary>
    public static async Task<Guid> AddChapterAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var added = await client.PostAsJsonAsync(
            VersionPath(id, "chapters"),
            new { title = ChapterTitle, text = ChapterText },
            cancellationToken);
        added.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            $"POST {VersionPath(id, "chapters")} answered {(int)added.StatusCode}.");
        return await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    /// <summary>Sets the version's description (#503), which a version needs before it is submitted.</summary>
    public static async Task DescribeAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var described = await client.PutAsJsonAsync(
            VersionPath(id, "description"),
            new { description = "Was die Apotheke täglich für saubere Hände tut." },
            cancellationToken);
        described.StatusCode.ShouldBe(
            HttpStatusCode.NoContent,
            $"PUT {VersionPath(id, "description")} answered {(int)described.StatusCode}.");
    }

    public static Task SubmitAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken) =>
        ShouldBeAcceptedAsync(client, id, "submit", cancellationToken);

    /// <summary>
    /// Publishes the version as <paramref name="publisher"/>. The run uses four eyes (ADR 0007), so the publisher is an
    /// editor who neither submitted the version nor approved its questions: <c>editor-c</c>.
    /// </summary>
    public static Task PublishAsync(
        HttpClient publisher,
        Guid id,
        CancellationToken cancellationToken) =>
        ShouldBeAcceptedAsync(publisher, id, "publish", cancellationToken);

    /// <summary>Approves every question of the version, as the calling editor.</summary>
    public static async Task ApproveAllAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        foreach (var question in (await ReadAsync(client, id, cancellationToken)).Questions)
        {
            var approve = VersionPath(id, $"questions/{question.Id}/approve");
            using var approved = await client.PostAsync(approve, null, cancellationToken);
            approved.StatusCode.ShouldBe(HttpStatusCode.OK, $"POST {approve} answered {(int)approved.StatusCode}.");
        }
    }

    /// <summary>
    /// A new course whose first version was submitted and approved by <paramref name="editor"/> and published by
    /// <paramref name="publisher"/>, another editor, as four eyes requires.
    /// </summary>
    public static async Task<WorkflowDraft> PublishedAsync(
        HttpClient editor,
        HttpClient publisher,
        CancellationToken cancellationToken)
    {
        var draft = await ReadyToSubmitAsync(editor, cancellationToken);
        await SubmitAsync(editor, draft.Id, cancellationToken);
        await ApproveAllAsync(editor, draft.Id, cancellationToken);
        await PublishAsync(publisher, draft.Id, cancellationToken);
        return draft;
    }

    /// <summary>
    /// A new course whose first version holds one PDF chapter, uploaded with the given bytes as the editor's browser
    /// uploads it, and one question on it, submitted and approved by the calling editor and published by
    /// <paramref name="publisher"/>, another editor, as four eyes requires: the version's id and the PDF chapter's.
    /// </summary>
    public static async Task<(Guid VersionId, Guid ChapterId)> PublishedWithPdfChapterAsync(
        HttpClient client,
        HttpClient publisher,
        byte[] bytes,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();
        Ensure.That(publisher).IsNotNull();
        Ensure.That(bytes).IsNotNull();

        Guid id;
        using (var created = await client.PostAsJsonAsync(
            Courses,
            new { title = $"Kühlkette {Guid.CreateVersion7()}" },
            cancellationToken))
        {
            created.StatusCode.ShouldBe(HttpStatusCode.Created, $"POST {Courses} answered {(int)created.StatusCode}.");
            id = await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        }

        await DescribeAsync(client, id, cancellationToken);
        using (var set = await client.PutAsJsonAsync(
            VersionPath(id, "blueprint"),
            new { questions = 1, passingScorePercent = 80, validityMonths = 12 },
            cancellationToken))
        {
            set.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                $"PUT {VersionPath(id, "blueprint")} answered {(int)set.StatusCode}.");
        }

        var chapter = await AddPdfChapterAsync(client, id, bytes, cancellationToken);

        using (var added = await client.PostAsJsonAsync(
            VersionPath(id, "questions"),
            SingleChoice(chapter),
            cancellationToken))
        {
            added.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                $"POST {VersionPath(id, "questions")} answered {(int)added.StatusCode}.");
        }

        await SubmitAsync(client, id, cancellationToken);
        await ApproveAllAsync(client, id, cancellationToken);
        await PublishAsync(publisher, id, cancellationToken);
        return (id, chapter);
    }

    /// <summary>
    /// Adds a PDF chapter titled "Merkblatt" to the version, its file uploaded with the given bytes as the editor's
    /// browser uploads it, and answers its id.
    /// </summary>
    public static async Task<Guid> AddPdfChapterAsync(
        HttpClient client,
        Guid id,
        byte[] pdf,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();
        Ensure.That(pdf).IsNotNull();

        WorkflowUpload upload;
        using (var requested = await client.PostAsJsonAsync(
            VersionPath(id, "uploads"),
            new { kind = "Pdf" },
            cancellationToken))
        {
            requested.StatusCode.ShouldBe(
                HttpStatusCode.OK,
                $"POST {VersionPath(id, "uploads")} answered {(int)requested.StatusCode} {await requested.Content.ReadAsStringAsync(cancellationToken)}");
            upload = (await requested.Content.ReadFromJsonAsync<WorkflowUpload>(cancellationToken)).ShouldNotBeNull();
        }

        using (var request = new HttpRequestMessage(
            HttpMethod.Put,
            upload.UploadUrl)
        { Content = new ByteArrayContent(pdf) })
        {
            request.Headers.Add("x-ms-blob-type", "BlockBlob");
            request.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(upload.ContentType);
            using var put = await Storage.SendAsync(request, cancellationToken);
            put.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                $"PUT of the upload answered {(int)put.StatusCode} {await put.Content.ReadAsStringAsync(cancellationToken)}");
        }

        using var added = await client.PostAsJsonAsync(
            VersionPath(id, "chapters"),
            new { title = "Merkblatt", kind = "Pdf", file = upload.BlobName },
            cancellationToken);
        added.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            $"POST {VersionPath(id, "chapters")} answered {(int)added.StatusCode} {await added.Content.ReadAsStringAsync(cancellationToken)}");
        return await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    /// <summary>Drafts the next version of a published one (<c>POST …/{id}/next</c>) and answers its id.</summary>
    public static async Task<Guid> DraftNextAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var drafted = await client.PostAsync(VersionPath(id, "next"), null, cancellationToken);
        drafted.StatusCode.ShouldBe(
            HttpStatusCode.Created,
            $"POST {VersionPath(id, "next")} answered {(int)drafted.StatusCode} {await drafted.Content.ReadAsStringAsync(cancellationToken)}");
        return await drafted.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    /// <summary>
    /// Sends one of the workflow's steps (submit, return, publish, retire) to the version: a return with a reason in its
    /// body, as #181 requires, every other step with no body.
    /// </summary>
    public static Task<HttpResponseMessage> StepAsync(
        HttpClient client,
        Guid id,
        string step,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();
        var body = step == "return" ? JsonContent.Create(new { reason = "Kapitel 2 braucht eine Quelle." }) : null;
        return client.PostAsync(VersionPath(id, step), body, cancellationToken);
    }

    /// <summary>Returns the version in review to draft with the given reason, and asserts that the edge accepted it.</summary>
    public static async Task ReturnAsync(
        HttpClient client,
        Guid id,
        string reason,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var response = await client.PostAsJsonAsync(VersionPath(id, "return"), new { reason }, cancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"POST {VersionPath(id, "return")} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
    }

    public static async Task<WorkflowVersion> ReadAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        using var response = await client.GetAsync(
            new Uri($"/editorial/course-versions/{id}", UriKind.Relative),
            cancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"GET /editorial/course-versions/{id} answered {(int)response.StatusCode}.");
        var version = await response.Content.ReadFromJsonAsync<WorkflowVersion>(cancellationToken);
        version.ShouldNotBeNull();
        return version;
    }

    /// <summary>The version's chapters and questions as the edge answers them, to compare a version before and after a change.</summary>
    public static async Task<string> ContentOfAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        var json = await client.GetStringAsync(
            new Uri($"/editorial/course-versions/{id}", UriKind.Relative),
            cancellationToken);
        using var document = JsonDocument.Parse(json);
        return $"{document.RootElement.GetProperty("chapters").GetRawText()}\n{document.RootElement.GetProperty("questions").GetRawText()}";
    }

    /// <summary>Whether the list of the versions of the given status holds the version, read a page at a time until the pages run out.</summary>
    public static async Task<bool> IsListedAsync(
        HttpClient client,
        string status,
        Guid id,
        CancellationToken cancellationToken)
    {
        Ensure.That(client).IsNotNull();

        for (var page = 1; ; page++)
        {
            var listed = await client.GetFromJsonAsync<WorkflowSummaryPage>(
                new Uri($"/editorial/course-versions?status={status}&page={page}&pageSize=100", UriKind.Relative),
                cancellationToken);
            listed.ShouldNotBeNull();
            listed.Items.ShouldAllBe(version => version.Status == status);
            if (listed.Items.Any(version => version.Id == id)) return true;

            if (listed.Items.Count == 0 || page * listed.PageSize >= listed.TotalCount) return false;
        }
    }

    public static async Task<string> CodeOfAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        Ensure.That(response).IsNotNull();

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        using var document = JsonDocument.Parse(body.Length == 0 ? "{}" : body);
        return document.RootElement.TryGetProperty(
            "code",
            out var code) ? code.GetString() ?? string.Empty : $"(no code in \"{body}\")";
    }

    private static async Task ShouldBeAcceptedAsync(
        HttpClient client,
        Guid id,
        string step,
        CancellationToken cancellationToken)
    {
        using var response = await StepAsync(client, id, step, cancellationToken);
        response.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            $"POST {VersionPath(id, step)} answered {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(cancellationToken)}");
    }

    private static Uri VersionPath(
        Guid id,
        string path) => new($"/editorial/course-versions/{id}/{path}", UriKind.Relative);

    private static object SingleChoice(Guid chapter) =>
        new
        {
            chapterId = chapter,
            text = "Wann desinfizieren Sie die Hände?",
            type = "SingleChoice",
            options = new[] { new { text = "Vor der Rezeptur", correct = true }, new { text = "Einmal am Tag", correct = false } },
        };

    /// <summary>A version that is ready to submit: its id, its course's, its chapter's and its question's.</summary>
    public sealed record WorkflowDraft(
        Guid Id,
        Guid CourseId,
        Guid Chapter,
        Guid Question);

    public sealed record WorkflowVersion(
        Guid Id,
        Guid CourseId,
        int Number,
        string Status,
        IReadOnlyList<WorkflowQuestion> Questions);

    public sealed record WorkflowQuestion(
        Guid Id,
        string Review);

    public sealed record WorkflowUpload(
        string BlobName,
        Uri UploadUrl,
        DateTimeOffset ExpiresAt,
        string ContentType,
        long MaxBytes);

    public sealed record WorkflowSummary(
        Guid Id,
        Guid CourseId,
        int Number,
        string Title,
        string Status);

    public sealed record WorkflowSummaryPage(
        IReadOnlyList<WorkflowSummary> Items,
        int TotalCount,
        int Page,
        int PageSize);
}

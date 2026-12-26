using System.Net;
using System.Net.Http.Json;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A version loaded in one snapshot while another editor's change lands between its queries: the read is read back as
/// one snapshot, and a change that loaded the version before the other question landed is told the version changed,
/// never a server error. The gate locks the answer options' table in ACCESS EXCLUSIVE mode, and the request it holds has
/// only read when it waits there, so nothing in the database ties its wait to the test's version: the gate's count is
/// <see cref="EditorialDatabase.WaitUntilBlockedOnTableAsync"/>, which counts every backend on the table. That is why
/// this class is in <see cref="EditorialTableGates"/>, which runs alone, and a load by Editorial's own consumers for
/// another version can still be counted there. Moved out of <see cref="EditorialQuestionRacesTests"/> unchanged on the
/// developer's decision on #561 Q1 (B): no production change for a test's sake.
/// </summary>
[Collection(EditorialTableGates.Name)]
[Trait("Module", "Editorial")]
public class EditorialSnapshotRacesTests(AspireFixture aspire)
{
    private static readonly Uri Courses = new("/editorial/courses", UriKind.Relative);

    [Fact]
    public async Task A_version_read_while_a_question_and_its_options_change_is_read_back_as_one_snapshot()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var id = await CreateAsync(client, cancellationToken);
        var chapter = await AddChapterAsync(client, id, cancellationToken);
        var question = await AddQuestionAsync(client, id, SingleChoice(chapter), cancellationToken);

        // The read loads the version, its chapters, its questions and their options in one query each. The gate locks
        // the options' table, so the read has read the question when it waits for the options; the gate then changes
        // the question's text and its options' texts and commits. Read in one snapshot, both are as they were.
        Task<HttpResponseMessage> read;
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var gate = new VersionLock(connection, transaction))
        {
            await using (var locked = new NpgsqlCommand(
                "LOCK TABLE editorial.course_version_answer_options IN ACCESS EXCLUSIVE MODE",
                connection,
                transaction))
            {
                await locked.ExecuteNonQueryAsync(cancellationToken);
            }

            read = client.GetAsync(new Uri($"/editorial/course-versions/{id}", UriKind.Relative), cancellationToken);
            await EditorialDatabase.WaitUntilBlockedOnTableAsync(connectionString, gate, 1, cancellationToken);
            await using (var changed = new NpgsqlCommand(
                """
                UPDATE editorial.course_version_questions SET text = 'Geändert' WHERE id = @question;
                UPDATE editorial.course_version_answer_options SET text = 'Geändert' WHERE question_id = @question;
                """,
                connection,
                transaction))
            {
                changed.Parameters.AddWithValue("question", question);
                await changed.ExecuteNonQueryAsync(cancellationToken);
            }

            await gate.CommitAsync(cancellationToken);
        }

        using var response = await read;
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var version = await response.Content.ReadFromJsonAsync<VersionView>(cancellationToken);
        var readBack = (version?.Questions ?? []).ShouldHaveSingleItem();
        readBack.Text.ShouldBe("Wann desinfizieren Sie die Hände?");
        readBack.Options.Select(option => option.Text).ShouldBe(
            ["Vor der Rezeptur", "Einmal am Tag"],
            "the options were read in another snapshot than their question");
    }

    [Theory]
    [InlineData("chapters")]
    [InlineData("questions")]
    public async Task An_addition_whose_load_sees_another_editors_question_land_between_its_queries_is_told_the_version_changed_never_a_server_error(string added)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("editor");
        var connectionString = await EditorialDatabase.ConnectionStringAsync(aspire, cancellationToken);
        var id = await CreateAsync(client, cancellationToken);
        var chapter = await AddChapterAsync(client, id, cancellationToken);
        var question = await AddQuestionAsync(client, id, SingleChoice(chapter), cancellationToken);
        var landed = Guid.CreateVersion7();

        // A change loads the version, its chapters, its questions and their options in one query each. The gate locks
        // the options' table, so the change has read the version (and its row version) and the one question when it
        // waits for the options. The gate then adds a second question with its options, as another editor's addition
        // would (copying the first, so every column is one the API writes), updates the version as that addition does,
        // and commits. The options the change then reads belong to a question its own query never saw: the version
        // changed under it, and it lost the race to the other editor. Whatever it loads, it must not answer 500.
        Task<HttpResponseMessage> change;
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await using (var gate = new VersionLock(connection, transaction))
        {
            await using (var locked = new NpgsqlCommand(
                "LOCK TABLE editorial.course_version_answer_options IN ACCESS EXCLUSIVE MODE",
                connection,
                transaction))
            {
                await locked.ExecuteNonQueryAsync(cancellationToken);
            }

            change = added == "chapters"
                ? client.PostAsJsonAsync(
                    new Uri($"/editorial/course-versions/{id}/chapters", UriKind.Relative),
                    new { title = "Flächendesinfektion", text = "Täglich …" },
                    cancellationToken)
                : client.PostAsJsonAsync(Questions(id), SingleChoice(chapter), cancellationToken);
            await EditorialDatabase.WaitUntilBlockedOnTableAsync(connectionString, gate, 1, cancellationToken);
            await using (var landing = new NpgsqlCommand(
                """
                INSERT INTO editorial.course_version_questions (id, chapter_id, course_version_id, position, provenance, origin, edit_history, approval_history, review, reviewed_at, reviewed_by, text, type)
                SELECT @landed, chapter_id, course_version_id, position + 1, provenance, 'HandWritten', 'Untouched', CASE WHEN review = 'Approved' THEN 'ApprovedOnce' ELSE 'NeverApproved' END, review, reviewed_at, reviewed_by, 'Wie lange wirkt das Mittel ein?', type
                FROM editorial.course_version_questions WHERE id = @question;
                INSERT INTO editorial.course_version_answer_options (id, correctness, position, question_id, text)
                SELECT gen_random_uuid(), correctness, position, @landed, text
                FROM editorial.course_version_answer_options WHERE question_id = @question;
                UPDATE editorial.course_versions SET title = title WHERE id = @id;
                """,
                connection,
                transaction))
            {
                landing.Parameters.AddWithValue("landed", landed);
                landing.Parameters.AddWithValue("question", question);
                landing.Parameters.AddWithValue("id", id);
                await landing.ExecuteNonQueryAsync(cancellationToken);
            }

            await gate.CommitAsync(cancellationToken);
        }

        using var response = await change;
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldNotBe(
            HttpStatusCode.InternalServerError,
            $"POST {added} answered a server error: {body}");

        // It loaded the version before the other question landed, so its row version is the one before: under one
        // snapshot (REPEATABLE READ) it saw none of the other question, and saving against the old row version loses.
        // The snapshot is taken at the version's own statement, before the gate commits, so it always loses (#170).
        response.StatusCode.ShouldBe(
            HttpStatusCode.Conflict,
            $"POST {added} saved over a version it read before the other question landed: {body}");
        (await CodeOfAsync(response, cancellationToken)).ShouldBe("editorial.course-version-changed", body);
        var version = await ReadAsync(client, id, cancellationToken);
        var questions = version.Questions ?? [];
        version.Chapters.Count.ShouldBe(1, "the refused addition left a chapter behind");
        questions.Select(read => read.Id).ShouldBe(
            [question, landed],
            "the refused addition changed the version's questions");

        questions.ShouldAllBe(read => read.Options.Count == 2, "a question lost or gained options in the race");
    }

    private static Uri Questions(Guid id) => new($"/editorial/course-versions/{id}/questions", UriKind.Relative);

    private static object SingleChoice(Guid chapter) =>
        Body(
            chapter,
            "Wann desinfizieren Sie die Hände?",
            "SingleChoice",
            ("Vor der Rezeptur", true),
            ("Einmal am Tag", false));

    private static object Body(
        Guid chapter,
        string text,
        string type,
        params (string Text, bool Correct)[] options) =>
        new { chapterId = chapter, text, type, options = options.Select(option => new { text = option.Text, correct = option.Correct }).ToList() };

    private static async Task<Guid> CreateAsync(
        HttpClient client,
        CancellationToken cancellationToken)
    {
        using var created = await client.PostAsJsonAsync(
            Courses,
            new { title = $"Hygiene {Guid.CreateVersion7()}" },
            cancellationToken);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await created.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<Guid> AddChapterAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        using var added = await client.PostAsJsonAsync(
            new Uri($"/editorial/course-versions/{id}/chapters", UriKind.Relative),
            new { title = "Händehygiene", text = "Vor und nach …" },
            cancellationToken);
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<Guid> AddQuestionAsync(
        HttpClient client,
        Guid id,
        object question,
        CancellationToken cancellationToken)
    {
        using var added = await client.PostAsJsonAsync(Questions(id), question, cancellationToken);
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        return await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
    }

    private static async Task<VersionView> ReadAsync(
        HttpClient client,
        Guid id,
        CancellationToken cancellationToken)
    {
        using var response = await client.GetAsync(
            new Uri($"/editorial/course-versions/{id}", UriKind.Relative),
            cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var version = await response.Content.ReadFromJsonAsync<VersionView>(cancellationToken);
        version.ShouldNotBeNull();
        return version;
    }

    private static async Task<string> CodeOfAsync(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var problem = await response.Content.ReadFromJsonAsync<Problem>(cancellationToken);
        return problem?.Code ?? string.Empty;
    }

    private sealed record VersionView(
        Guid Id,
        IReadOnlyList<ChapterView> Chapters,
        IReadOnlyList<QuestionView>? Questions);

    private sealed record ChapterView(Guid Id);

    private sealed record QuestionView(
        Guid Id,
        Guid ChapterId,
        string Type,
        string Text,
        IReadOnlyList<OptionView> Options);

    private sealed record OptionView(string Text);

    private sealed record Problem(string Code);
}

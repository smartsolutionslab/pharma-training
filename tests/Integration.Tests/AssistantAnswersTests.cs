using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;
using SmartSolutionsLab.PharmaTraining.Tests.Fakes;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.EditorialWorkflow;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// The assistant through the edge (#616 T15), answering with the host's stand-in model and searching Editorial with the
/// fixture's embeddings stand-in, which embeds by word hashes. A message that is a tool's name and a JSON object makes
/// the stand-in call that tool with those arguments and answer <c>The tool said: </c> and its result. The tools call
/// Editorial and Compliance through the edge as the caller: a published chapter is found and named as the answer's
/// source, a member's open courses come from Compliance, and Compliance's refusals reach the model as the assistant's
/// own codes. The tool's passages are the five nearest, and another course's passage of fewer words that holds a twin
/// of the word asked lies nearer than the course's own (#789), so the test publishes such a rival first and finds its
/// course's passage among them by its course, never by its place. Its word shares no dimension with the passage every
/// course holds (<see cref="EditorialWorkflow.SearchWord"/>), so the run's courses never all lie nearer. #684: a run reads only the pharmacy the panel's state selected; a call for another fails in the
/// assistant, though the caller is a member there. The agent runs as employee-a (three runs here and two in
/// AssistantAssignCourseTests, below <see cref="AspireFixture.AgentRunLimit"/>), employee-b and employee-c, never as
/// visitor, whose whole run budget AgentUiTests spends; <c>POST /assistant/answers</c> has a budget of its own.
/// </summary>
[Collection(EditorialDrafts.Name)]
[Trait("Module", "Assistant")]
[Trait("Module", "Compliance")]
[Trait("Module", "Editorial")]
public class AssistantAnswersTests(AspireFixture aspire)
{
    private const string StartedType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipStartedV1";

    private static readonly Uri Answers = new("/assistant/answers", UriKind.Relative);

    private static readonly TimeSpan Within = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly OrganisationDatabase organisation = new(aspire);

    [Fact]
    public async Task The_search_tool_returns_the_published_passage_and_the_answer_names_its_course_and_chapter()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var editor = await aspire.CreateHostClientAsync("editor");
        using var publisher = await aspire.CreateHostClientAsync(Publisher);
        using var generator = new FakeEmbeddingGenerator(VectorTables.Dimensions);
        var word = SearchWord("Rezepturhygiene");
        var twin = generator.TwinOf(word);
        var rivalChapter = await PublishedChapterAsync(
            editor,
            publisher,
            "Aushang",
            $"{twin} {twin} {twin}",
            twin,
            cancellationToken);
        await using var rival = new PublishedRival(editor, rivalChapter.VersionId);
        var published = await PublishedChapterAsync(
            editor,
            publisher,
            "Rezeptur",
            $"Vor der Herstellung gilt {word} für jeden Arbeitsplatz.",
            word,
            cancellationToken);
        var message = $$"""search_course_content {"question": "{{word}}"}""";
        using var learner = await aspire.CreateHostClientAsync("employee-c");

        var events = await RunAsync(learner, message, null, cancellationToken);

        ToolName(events).ShouldBe("search_course_content");
        var result = ObjectResult(events);
        var passages = result["passages"].ShouldBeOfType<JsonArray>().Select(passage => passage!.AsObject()).ToList();
        // By course and chapter: every published course also holds the shared chapter, which may be among the nearest.
        var own = passages
            .Where(passage => passage["courseId"]!.GetValue<Guid>() == published.CourseId)
            .Where(passage => passage["chapterId"]!.GetValue<Guid>() == published.ChapterId)
            .ToList();
        var found = own.ShouldHaveSingleItem($"the published passage is among those the tool returns: {result}");
        found["text"]!.GetValue<string>().ShouldContain(word, customMessage: "the passage holds the only word asked");
        var text = Text(events);
        text.ShouldStartWith("The tool said: ");
        JsonNode.DeepEquals(JsonNode.Parse(text["The tool said: ".Length..]), result).ShouldBeTrue(text);

        using var visitor = await aspire.CreateHostClientAsync("visitor");
        using var response = await visitor.PostAsJsonAsync(
            Answers,
            new { question = message, pharmacyId = (Guid?)null },
            cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var answer = JsonSerializer.Deserialize<Answer>(body, JsonSerializerOptions.Web).ShouldNotBeNull();
        answer.Text.ShouldStartWith("The tool said: ", customMessage: body);
        answer.Sources.ShouldContain(
            source => source.CourseId == published.CourseId
                && source.ChapterId == published.ChapterId
                && source.CourseTitle.StartsWith("Hygiene ", StringComparison.Ordinal)
                && source.ChapterTitle == "Rezeptur",
            body);
    }

    [Fact]
    public async Task A_member_gets_their_open_courses_and_a_non_member_is_told_the_module_found_nothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var pharmacy = await PharmacyAsync(cancellationToken);
        var course = await ComplianceCourseAsync(cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        await AssignAsync(manager, pharmacy, course, cancellationToken);
        var message = $$"""list_my_open_courses {"pharmacy": "{{pharmacy}}", "page": 1, "pageSize": 10}""";
        using var member = await aspire.CreateHostClientAsync("employee-a");
        using var nonMember = await aspire.CreateHostClientAsync("employee-b");

        var memberEvents = await RunAsync(member, message, pharmacy, cancellationToken);
        var nonMemberEvents = await RunAsync(nonMember, message, pharmacy, cancellationToken);

        ToolName(memberEvents).ShouldBe("list_my_open_courses");
        var page = ObjectResult(memberEvents);
        var item = page["items"].ShouldBeOfType<JsonArray>().ShouldHaveSingleItem()!.AsObject();
        item["courseId"]!.GetValue<Guid>().ShouldBe(course.Id);
        item["courseTitle"]!.GetValue<string>().ShouldBe(course.Title);
        ToolName(nonMemberEvents).ShouldBe("list_my_open_courses");
        ToolResult(nonMemberEvents).ShouldStartWith("Failed: assistant.module-not-found: ");
    }

    [Fact]
    public async Task A_member_whose_role_may_not_view_the_team_is_told_the_module_refused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var pharmacy = await PharmacyAsync(cancellationToken);
        var message = $$"""list_team_overdue_courses {"pharmacy": "{{pharmacy}}", "page": 1, "pageSize": 10}""";
        using var employee = await aspire.CreateHostClientAsync("employee-a");

        var events = await RunAsync(employee, message, pharmacy, cancellationToken);

        ToolName(events).ShouldBe("list_team_overdue_courses");
        ToolResult(events).ShouldStartWith("Failed: assistant.module-refused: ");
    }

    [Fact]
    public async Task A_members_call_for_a_pharmacy_the_panel_did_not_select_fails_in_the_assistant_though_compliance_would_answer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var called = await PharmacyAsync(cancellationToken);
        var selected = await PharmacyAsync(cancellationToken);
        var message = $$"""list_my_open_courses {"pharmacy": "{{called}}", "page": 1, "pageSize": 10}""";
        using var member = await aspire.CreateHostClientAsync("employee-a");

        var events = await RunAsync(member, message, selected, cancellationToken);

        // employee-a is a member of both pharmacies, so only the selected pharmacy stands in the call's way.
        ToolName(events).ShouldBe("list_my_open_courses");
        ToolResult(events).ShouldStartWith("Failed: assistant.not-the-selected-pharmacy: ");

        // Outside an agent run, the assistant's own endpoint reads the called pharmacy: Compliance answers there.
        using var direct = await member.GetAsync(
            new Uri($"/assistant/my-open-courses?pharmacyId={called}", UriKind.Relative),
            cancellationToken);
        var page = await direct.Content.ReadAsStringAsync(cancellationToken);
        direct.StatusCode.ShouldBe(HttpStatusCode.OK, page);
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401_for_an_answer()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var anonymous = aspire.CreateHostClient();

        using var response = await anonymous.PostAsJsonAsync(
            Answers,
            new { question = "Was ist Händehygiene?", pharmacyId = (Guid?)null },
            cancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    /// <summary>
    /// One run of the assistant on the message through the edge's panel endpoint, with <paramref name="pharmacy"/> as
    /// the panel's selected pharmacy if any, as its events.
    /// </summary>
    private static async Task<List<JsonObject>> RunAsync(
        HttpClient caller,
        string message,
        Guid? pharmacy,
        CancellationToken cancellationToken)
    {
        var json = new JsonObject
        {
            ["id"] = "message-1",
            ["role"] = "user",
            ["content"] = message,
        };
        var run = new JsonObject
        {
            ["threadId"] = $"thread-{Guid.CreateVersion7():N}",
            ["runId"] = $"run-{Guid.CreateVersion7():N}",
            ["state"] = pharmacy is { } selected
                ? new JsonObject { ["pharmacyId"] = selected.ToString() }
                : [],
            ["messages"] = new JsonArray(json),
            ["tools"] = new JsonArray(),
            ["context"] = new JsonArray(),
            ["forwardedProps"] = new JsonObject(),
        };
        using var content = new StringContent(run.ToJsonString(), Encoding.UTF8, "application/json");
        using var response = await caller.PostAsync(
            new Uri("/agents/assistant", UriKind.Relative),
            content,
            cancellationToken);
        var stream = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, stream);
        return
        [
            .. stream.Split('\n')
                .Where(line => line.StartsWith("data:", StringComparison.Ordinal))
                .Select(line => JsonNode.Parse(line["data:".Length..])!.AsObject()),
        ];
    }

    private static string ToolName(IEnumerable<JsonObject> events) =>
        events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START")["toolCallName"]!.GetValue<string>();

    /// <summary>The run's one tool result as the model was given it: a JSON value, or a refusal's text.</summary>
    private static string ToolResult(IEnumerable<JsonObject> events)
    {
        var content = events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT")["content"]!.GetValue<string>();
        if (!content.StartsWith('"')) return content;

        return JsonSerializer.Deserialize<string>(content).ShouldNotBeNull();
    }

    /// <summary>The run's one tool result, which must be a JSON object, not a refusal's text.</summary>
    private static JsonObject ObjectResult(IEnumerable<JsonObject> events)
    {
        var result = ToolResult(events);
        result.ShouldStartWith("{");
        return JsonNode.Parse(result).ShouldBeOfType<JsonObject>(result);
    }

    private static string Text(IEnumerable<JsonObject> events) => string.Concat(events
        .Where(agUiEvent => Type(agUiEvent) == "TEXT_MESSAGE_CONTENT")
        .Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>()));

    private static string Type(JsonObject agUiEvent) => agUiEvent["type"]!.GetValue<string>();

    /// <summary>Assigns the course to employee-a through the edge, due in a month.</summary>
    private static async Task AssignAsync(
        HttpClient manager,
        Guid pharmacy,
        ComplianceCourse course,
        CancellationToken cancellationToken)
    {
        var dueDate = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(30);
        var payload = new { courseId = course.Id, personIds = new[] { course.Learner }, dueDate };
        using var response = await manager.PostAsJsonAsync(
            new Uri($"/compliance/pharmacies/{pharmacy}/assignments", UriKind.Relative),
            payload,
            cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, body);
        var answer = JsonSerializer.Deserialize<AssignmentAnswer>(body, JsonSerializerOptions.Web).ShouldNotBeNull();
        answer.Refused.ShouldBeEmpty(body);
    }

    private static MembershipEvent Started(
        Guid personId,
        Guid pharmacyId,
        string displayName,
        string role) =>
        new(
            Guid.CreateVersion7(),
            personId,
            pharmacyId,
            displayName,
            "Pta",
            role,
            TimeProvider.System.GetUtcNow(),
            new EventMetadata(Guid.CreateVersion7(), TimeProvider.System.GetUtcNow()));

    /// <summary>
    /// A published course whose chapter, titled <paramref name="title"/>, holds <paramref name="text"/>, once search
    /// finds <paramref name="word"/>.
    /// </summary>
    private static async Task<PublishedChapter> PublishedChapterAsync(
        HttpClient editor,
        HttpClient publisher,
        string title,
        string text,
        string word,
        CancellationToken cancellationToken)
    {
        var draft = await ReadyToSubmitAsync(editor, cancellationToken);
        var chapters = new Uri($"/editorial/course-versions/{draft.Id}/chapters", UriKind.Relative);
        Guid chapter;
        using (var added = await editor.PostAsJsonAsync(chapters, new { title, text }, cancellationToken))
        {
            added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync(cancellationToken));
            chapter = await added.Content.ReadFromJsonAsync<Guid>(cancellationToken);
        }

        await SubmitAsync(editor, draft.Id, cancellationToken);
        await ApproveAllAsync(editor, draft.Id, cancellationToken);
        await PublishAsync(publisher, draft.Id, cancellationToken);

        // Editorial indexes a published version on a local request of its own: wait until its search finds the word.
        var search = new Uri(
            $"/editorial/course-content/search?question={Uri.EscapeDataString(word)}",
            UriKind.Relative);
        await Eventually.UntilAsync(
            token => editor.GetStringAsync(search, token),
            found => found.Contains(word, StringComparison.Ordinal),
            Within,
            Interval,
            cancellationToken);
        return new PublishedChapter(draft.Id, draft.CourseId, chapter);
    }

    /// <summary>A pharmacy of its own in Compliance: developer as its manager, employee-a as its employee.</summary>
    private async Task<Guid> PharmacyAsync(CancellationToken cancellationToken)
    {
        var pharmacy = Guid.CreateVersion7();
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(await organisation.SubjectOfAsync("developer"), pharmacy, "Mara Manager", "Manager"),
            cancellationToken);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(await organisation.SubjectOfAsync("employee-a"), pharmacy, "Anna Arndt", "Employee"),
            cancellationToken);
        return pharmacy;
    }

    /// <summary>A course of its own at version 1 in Compliance, as Editorial's V3 announces it.</summary>
    private async Task<ComplianceCourse> ComplianceCourseAsync(CancellationToken cancellationToken)
    {
        var courseId = Guid.CreateVersion7();
        var title = $"Hygiene {Guid.CreateVersion7()}";
        IReadOnlyList<SentChapter> chapters =
        [
            new SentChapter(Guid.CreateVersion7(), 1, "Grundlagen", "Text", null, "# Grundlagen", null),
        ];
        var announcement = await CourseVersionClaimChecks.AnnouncedAsync(
            aspire,
            courseId,
            Guid.CreateVersion7(),
            1,
            title,
            24,
            null,
            chapters,
            Guid.CreateVersion7(),
            TimeProvider.System.GetUtcNow(),
            cancellationToken);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            CourseVersionClaimChecks.PublishedType,
            announcement,
            cancellationToken);
        return new ComplianceCourse(courseId, title, await organisation.SubjectOfAsync("employee-a"));
    }

    private sealed record PublishedChapter(
        Guid VersionId,
        Guid CourseId,
        Guid ChapterId);

    /// <summary>
    /// #789: another course, published before the test's own, whose chapter holds a twin of the test's word three times,
    /// so its passage lies nearer to the word than the test's own, as one of the run's other courses may. Disposing
    /// retires it, whatever the test came to, so no later search of the run meets it.
    /// </summary>
    private sealed class PublishedRival(
        HttpClient editor,
        Guid version) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            using var retired = await StepAsync(editor, version, "retire", CancellationToken.None);
            var body = await retired.Content.ReadAsStringAsync(CancellationToken.None);
            retired.StatusCode.ShouldBe(HttpStatusCode.OK, $"the rival {version} was not retired: {body}");
        }
    }

    private sealed record ComplianceCourse(
        Guid Id,
        string Title,
        Guid Learner);

    private sealed record Answer(
        string Text,
        IReadOnlyList<Source> Sources);

    private sealed record Source(
        Guid CourseId,
        Guid ChapterId,
        string CourseTitle,
        string ChapterTitle);

    private sealed record AssignmentAnswer(IReadOnlyList<RefusedLearner> Refused);

    private sealed record RefusedLearner(
        Guid PersonId,
        string Code);

    private sealed record EventMetadata(
        Guid EventIdentifier,
        DateTimeOffset OccurredAt);

    private sealed record MembershipEvent(
        Guid MembershipId,
        Guid PersonId,
        Guid PharmacyId,
        string DisplayName,
        string JobFunction,
        string Role,
        DateTimeOffset StartedAt,
        EventMetadata Metadata);

    private sealed record SentChapter(
        Guid ChapterId,
        int Position,
        string Title,
        string Kind,
        int? VideoDurationSeconds,
        string? Text,
        string? File);
}

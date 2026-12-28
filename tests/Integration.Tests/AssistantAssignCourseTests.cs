using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Npgsql;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// Assigning a course through the assistant, end to end (#616 T24, D17–D20): the panel's run reaches the edge's
/// <c>POST /agents/assistant</c> with the selected pharmacy in its state, the host's stand-in model calls
/// <c>assign_course</c> with the message's JSON, and the run ends with an AG-UI interrupt for that call, having sent
/// nothing. The next run answers the interrupt in <c>resume</c>: approved, the host checks it against the call the
/// conversation holds and the command assigns through Compliance's endpoint as the caller; declined or cancelled, nothing
/// is sent. Each test has a pharmacy of its own in Compliance (its manager, a learner with a distinctive name and an
/// employee who may not assign) and a course of its own announced to Compliance and Catalog. The agent's run budget is
/// <see cref="AspireFixture.AgentRunLimit"/> a user, so the runs are spread: developer (two tests) and owner (three tests)
/// manage, employee-a is the member who may not assign, employee-b sends the one run with a stray resume. #662: a call
/// for another pharmacy than the one the panel's state selected fails in the assistant, though the caller manages it.
/// </summary>
[Trait("Module", "Assistant")]
[Trait("Module", "Catalog")]
[Trait("Module", "Compliance")]
public class AssistantAssignCourseTests(AspireFixture aspire)
{
    private const string StartedType = "SmartSolutionsLab.PharmaTraining.Contracts.Organisation.MembershipStartedV1";
    private const string InPharmacy = "select count(*) from compliance.assignments where pharmacy_id = @id";

    private static readonly Uri Agent = new("/agents/assistant", UriKind.Relative);

    private readonly OrganisationDatabase organisation = new(aspire);

    [Fact]
    public async Task A_confirmed_call_assigns_the_course_to_the_named_learner_and_the_answer_comes_from_its_result()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await ArrangeAsync("developer", cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        var first = FirstRun(setting, [setting.LearnerName]);

        var asked = await RunAsync(manager, first, cancellationToken);

        var call = Interrupted(asked);
        call.Name.ShouldBe("assign_course");
        call.Arguments["learners"]!.AsArray().Select(learner => learner!.GetValue<string>()).ShouldBe([setting.LearnerName]);
        (await CountAsync(setting.Pharmacy, cancellationToken)).ShouldBe(0, "nothing is sent before the user confirms");

        var confirmed = await RunAsync(manager, Resolved(first, call, approved: true), cancellationToken);

        var result = ToolResult(confirmed, call.CallId);
        result.ShouldStartWith("{");
        var assignment = JsonNode.Parse(result)!.AsObject();
        assignment["courseTitle"]!.GetValue<string>().ShouldBe(setting.CourseTitle, result);
        List<string> assigned = [.. assignment["assigned"]!.AsArray().Select(name => name!.GetValue<string>())];
        assigned.ShouldBe([setting.LearnerName], result);
        assignment["refused"]!.AsArray().ShouldBeEmpty(result);
        Text(confirmed).ShouldStartWith("The tool said: ");
        var rows = await AssignmentsAsync(setting.Pharmacy, cancellationToken);
        var row = rows.ShouldHaveSingleItem();
        row.LearnerId.ShouldBe(setting.Learner);
        row.CourseId.ShouldBe(setting.Course);
        row.DueDate.ShouldBe(InAMonth());
        row.Status.ShouldBe("Open");
    }

    [Fact]
    public async Task A_declined_call_is_answered_as_rejected_and_nothing_is_assigned()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await ArrangeAsync("developer", cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("developer");
        var first = FirstRun(setting, [setting.LearnerName]);
        var call = Interrupted(await RunAsync(manager, first, cancellationToken));

        var declined = await RunAsync(manager, Resolved(first, call, approved: false), cancellationToken);

        ToolResult(declined, call.CallId).ShouldContain("reject", Case.Insensitive);
        Outcome(declined).ShouldNotBe("interrupt");
        (await CountAsync(setting.Pharmacy, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task Another_message_cancels_the_call_which_is_answered_as_not_confirmed_and_nothing_is_assigned()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await ArrangeAsync("owner", cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("owner");
        var first = FirstRun(setting, [setting.LearnerName]);
        var call = Interrupted(await RunAsync(manager, first, cancellationToken));

        var cancelled = await RunAsync(manager, Cancelled(first, call, "Lieber doch nicht."), cancellationToken);

        // The cancelled call keeps its place in the history with a result saying it was not confirmed, which the host
        // gives the model; the stand-in answers the new message, so the run asks for no confirmation of it again.
        cancelled.ShouldNotContain(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START" && Name(agUiEvent) == "assign_course");
        cancelled.ShouldNotContain(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT" && CallId(agUiEvent) == call.CallId);
        Outcome(cancelled).ShouldNotBe("interrupt");
        (await CountAsync(setting.Pharmacy, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task An_approval_of_other_arguments_than_the_call_is_refused_as_a_mismatch_and_nothing_is_assigned()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await ArrangeAsync("owner", cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("owner");
        var first = FirstRun(setting, [setting.LearnerName]);
        var call = Interrupted(await RunAsync(manager, first, cancellationToken));
        var other = call.Arguments.DeepClone().AsObject();
        other["learners"] = new JsonArray(setting.OtherName);

        using var response = await PostAsync(
            manager,
            Resolved(first, call, approved: true, other),
            cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict, body);
        body.ShouldContain("agents.confirmation-mismatch");
        (await CountAsync(setting.Pharmacy, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task A_confirmed_call_for_another_pharmacy_than_the_selected_one_fails_and_nothing_is_assigned()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await ArrangeAsync("owner", cancellationToken);
        using var manager = await aspire.CreateHostClientAsync("owner");
        var selected = Guid.CreateVersion7();
        var first = FirstRun(setting, [setting.LearnerName]);
        first["state"] = new JsonObject { ["pharmacyId"] = selected.ToString() };
        var call = Interrupted(await RunAsync(manager, first, cancellationToken));
        call.Arguments["pharmacy"]!.GetValue<string>().ShouldBe(setting.Pharmacy.ToString());

        var confirmed = await RunAsync(manager, Resolved(first, call, approved: true), cancellationToken);

        // The owner manages the pharmacy the call names, so only the selected pharmacy stands in its way.
        ToolResult(confirmed, call.CallId).ShouldStartWith("Failed: assistant.not-the-selected-pharmacy: ");
        (await CountAsync(setting.Pharmacy, cancellationToken)).ShouldBe(0);
        (await CountAsync(selected, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task A_resume_for_a_call_the_history_does_not_hold_is_refused_as_an_invalid_confirmation()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var caller = await aspire.CreateHostClientAsync("employee-b");
        var pharmacy = Guid.CreateVersion7();
        var setting = new Setting(
            pharmacy,
            Guid.CreateVersion7(),
            "Kein Kurs",
            Guid.CreateVersion7(),
            "Niemand Bekannt",
            "Auch Niemand");
        var run = FirstRun(setting, ["Niemand Bekannt"]);
        var json = new JsonObject
        {
            ["interruptId"] = $"interrupt-{Guid.CreateVersion7():N}",
            ["status"] = "resolved",
            ["payload"] = new JsonObject
            {
                ["approved"] = true,
                ["toolCall"] = new JsonObject
                {
                    ["callId"] = $"call-{Guid.CreateVersion7():N}",
                    ["name"] = "assign_course",
                    ["arguments"] = Arguments(pharmacy, "Kein Kurs", ["Niemand Bekannt"]),
                },
            },
        };
        run["resume"] = new JsonArray(json);

        using var response = await PostAsync(caller, run, cancellationToken);

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest, body);
        body.ShouldContain("agents.invalid-confirmation");
        (await CountAsync(pharmacy, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task A_member_whose_role_may_not_assign_confirms_and_is_told_the_module_refused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var setting = await ArrangeAsync("developer", cancellationToken);
        using var employee = await aspire.CreateHostClientAsync("employee-a");
        var first = FirstRun(setting, [setting.LearnerName]);
        var call = Interrupted(await RunAsync(employee, first, cancellationToken));

        var confirmed = await RunAsync(employee, Resolved(first, call, approved: true), cancellationToken);

        ToolResult(confirmed, call.CallId).ShouldStartWith("Failed: assistant.module-refused: ");
        (await CountAsync(setting.Pharmacy, cancellationToken)).ShouldBe(0);
    }

    [Fact]
    public async Task An_anonymous_caller_gets_401_for_an_assignment()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var anonymous = aspire.CreateHostClient();
        var body = new JsonObject
        {
            ["courseTitle"] = "Hygiene",
            ["learners"] = new JsonArray("Niemand Bekannt"),
            ["dueDate"] = InAMonth().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["recurrenceMonths"] = null,
        };
        using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

        using var response = await anonymous.PostAsync(
            new Uri($"/assistant/pharmacies/{Guid.CreateVersion7()}/assignments", UriKind.Relative),
            content,
            cancellationToken);

        response.StatusCode.ShouldBe(
            HttpStatusCode.Unauthorized,
            await response.Content.ReadAsStringAsync(cancellationToken));
    }

    private static DateOnly InAMonth() => DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(30);

    /// <summary><c>assign_course</c>'s arguments as the model passes them: the pharmacy, the title, names and a date.</summary>
    private static JsonObject Arguments(
        Guid pharmacy,
        string courseTitle,
        IReadOnlyList<string> learners) =>
        new()
        {
            ["pharmacy"] = pharmacy.ToString(),
            ["courseTitle"] = courseTitle,
            ["learners"] = new JsonArray([.. learners.Select(learner => (JsonNode?)JsonValue.Create(learner))]),
            ["dueDate"] = InAMonth().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["recurrenceMonths"] = null,
        };

    /// <summary>
    /// The panel's first run: the message names <c>assign_course</c> and its arguments, which the stand-in model calls
    /// with them, and the state holds the selected pharmacy.
    /// </summary>
    private static JsonObject FirstRun(
        Setting setting,
        IReadOnlyList<string> learners)
    {
        var json = new JsonObject
        {
            ["id"] = "message-1",
            ["role"] = "user",
            ["content"] = $"assign_course {Arguments(setting.Pharmacy, setting.CourseTitle, learners).ToJsonString()}",
        };

        return new()
        {
            ["threadId"] = $"thread-{Guid.CreateVersion7():N}",
            ["runId"] = $"run-{Guid.CreateVersion7():N}",
            ["state"] = new JsonObject { ["pharmacyId"] = setting.Pharmacy.ToString() },
            ["messages"] = new JsonArray(json),
            ["tools"] = new JsonArray(),
            ["context"] = new JsonArray(),
            ["forwardedProps"] = new JsonObject(),
        };
    }

    /// <summary>The first run's messages followed by the assistant's call the run ended on, as the panel keeps them.</summary>
    private static JsonObject Continued(
        JsonObject first,
        Interruption call)
    {
        var run = first.DeepClone().AsObject();
        run["runId"] = $"run-{Guid.CreateVersion7():N}";
        var json = new JsonObject
        {
            ["id"] = call.CallId,
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = call.Name,
                ["arguments"] = call.ArgumentsText,
            },
        };
        var otherJson = new JsonObject
        {
            ["id"] = "message-2",
            ["role"] = "assistant",
            ["toolCalls"] = new JsonArray(json),
        };
        run["messages"]!.AsArray().Add(otherJson);
        return run;
    }

    /// <summary>The next run answering the interrupt with the call, approved or declined (D18 step 3).</summary>
    private static JsonObject Resolved(
        JsonObject first,
        Interruption call,
        bool approved,
        JsonObject? arguments = null)
    {
        var run = Continued(first, call);
        var json = new JsonObject
        {
            ["interruptId"] = call.InterruptId,
            ["status"] = "resolved",
            ["payload"] = new JsonObject
            {
                ["approved"] = approved,
                ["toolCall"] = new JsonObject
                {
                    ["callId"] = call.CallId,
                    ["name"] = call.Name,
                    ["arguments"] = (arguments ?? call.Arguments).DeepClone(),
                },
            },
        };
        run["resume"] = new JsonArray(json);
        return run;
    }

    /// <summary>The next run with a new message, which cancels the pending interrupt (D18 step 3).</summary>
    private static JsonObject Cancelled(
        JsonObject first,
        Interruption call,
        string message)
    {
        var run = Continued(first, call);
        var json = new JsonObject
        {
            ["id"] = "message-3",
            ["role"] = "user",
            ["content"] = message,
        };
        run["messages"]!.AsArray().Add(json);
        var otherJson = new JsonObject
        {
            ["interruptId"] = call.InterruptId,
            ["status"] = "cancelled",
            ["metadata"] = new JsonObject { ["toolCallId"] = call.CallId },
        };
        run["resume"] = new JsonArray(otherJson);
        return run;
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient caller,
        JsonObject run,
        CancellationToken cancellationToken)
    {
        using var content = new StringContent(run.ToJsonString(), Encoding.UTF8, "application/json");
        return await caller.PostAsync(Agent, content, cancellationToken);
    }

    /// <summary>One run of the assistant through the edge, as its events.</summary>
    private static async Task<List<JsonObject>> RunAsync(
        HttpClient caller,
        JsonObject run,
        CancellationToken cancellationToken)
    {
        using var response = await PostAsync(caller, run, cancellationToken);
        var stream = await response.Content.ReadAsStringAsync(cancellationToken);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, stream);
        return
        [
            .. stream.Split('\n')
                .Where(line => line.StartsWith("data:", StringComparison.Ordinal))
                .Select(line => JsonNode.Parse(line["data:".Length..])!.AsObject()),
        ];
    }

    /// <summary>
    /// The run's end as AG-UI's interrupt outcome for its one tool call (D18 step 1): the call streamed, then
    /// <c>RUN_FINISHED</c> with one <c>tool_call</c> interrupt naming that call.
    /// </summary>
    private static Interruption Interrupted(List<JsonObject> events)
    {
        var stream = string.Join('\n', events.Select(agUiEvent => agUiEvent.ToJsonString()));
        var finished = events.Last();
        Type(finished).ShouldBe("RUN_FINISHED", stream);
        var outcome = finished["outcome"].ShouldBeOfType<JsonObject>(stream);
        outcome["type"]!.GetValue<string>().ShouldBe("interrupt", stream);
        var interrupt = outcome["interrupts"]!.AsArray().ShouldHaveSingleItem()!.AsObject();
        interrupt["reason"]!.GetValue<string>().ShouldBe("tool_call", stream);
        var start = events.Single(agUiEvent => Type(agUiEvent) == "TOOL_CALL_START");
        var callId = CallId(start).ShouldNotBeNull(stream);
        interrupt["toolCallId"]!.GetValue<string>().ShouldBe(callId, stream);
        var arguments = string.Concat(events
            .Where(agUiEvent => Type(agUiEvent) == "TOOL_CALL_ARGS" && CallId(agUiEvent) == callId)
            .Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>()));
        events.ShouldNotContain(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT", stream);
        return new Interruption(
            interrupt["id"]!.GetValue<string>(),
            callId,
            Name(start),
            arguments,
            JsonNode.Parse(arguments)!.AsObject());
    }

    /// <summary>The run's result for the call as the model was given it: a JSON value, or a refusal's text.</summary>
    private static string ToolResult(
        List<JsonObject> events,
        string callId)
    {
        var stream = string.Join('\n', events.Select(agUiEvent => agUiEvent.ToJsonString()));
        var content = events
            .Where(agUiEvent => Type(agUiEvent) == "TOOL_CALL_RESULT" && CallId(agUiEvent) == callId)
            .ShouldHaveSingleItem(stream)["content"]!.GetValue<string>();
        if (!content.StartsWith('"')) return content;

        return JsonSerializer.Deserialize<string>(content).ShouldNotBeNull();
    }

    /// <summary>The type of the run's <c>RUN_FINISHED</c> outcome, or <c>success</c> when it has none.</summary>
    private static string Outcome(List<JsonObject> events)
    {
        var finished = events.Last();
        Type(finished).ShouldBe("RUN_FINISHED");
        return finished["outcome"]?["type"]?.GetValue<string>() ?? "success";
    }

    private static string Text(IEnumerable<JsonObject> events) => string.Concat(events
        .Where(agUiEvent => Type(agUiEvent) == "TEXT_MESSAGE_CONTENT")
        .Select(agUiEvent => agUiEvent["delta"]!.GetValue<string>()));

    private static string Type(JsonObject agUiEvent) => agUiEvent["type"]!.GetValue<string>();

    private static string? Name(JsonObject agUiEvent) => agUiEvent["toolCallName"]?.GetValue<string>();

    private static string? CallId(JsonObject agUiEvent) => agUiEvent["toolCallId"]?.GetValue<string>();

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
    /// A pharmacy of its own in Compliance, the manager signed in as <paramref name="manager"/>, employee-b its learner
    /// under a distinctive name and employee-a an employee who may not assign; and a course of its own at version 1,
    /// announced once to Compliance and Catalog, which both have handled it.
    /// </summary>
    private async Task<Setting> ArrangeAsync(
        string manager,
        CancellationToken cancellationToken)
    {
        var pharmacy = Guid.CreateVersion7();
        var learner = await organisation.SubjectOfAsync("employee-b");
        var suffix = Guid.CreateVersion7().ToString("N");
        var learnerName = $"Lena Lernt {suffix}";
        var otherName = $"Emil Angestellt {suffix}";
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(await organisation.SubjectOfAsync(manager), pharmacy, $"Mara Manager {suffix}", "Manager"),
            cancellationToken);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(learner, pharmacy, learnerName, "Employee"),
            cancellationToken);
        await ComplianceDatabase.DeliverAsync(
            aspire,
            StartedType,
            Started(await organisation.SubjectOfAsync("employee-a"), pharmacy, otherName, "Employee"),
            cancellationToken);

        var course = Guid.CreateVersion7();
        var title = $"Hygiene {suffix}";
        IReadOnlyList<SentChapter> chapters =
        [
            new SentChapter(Guid.CreateVersion7(), 1, "Grundlagen", "Text", null, "# Grundlagen", null),
        ];
        var announcement = await CourseVersionClaimChecks.AnnouncedAsync(
            aspire,
            course,
            Guid.CreateVersion7(),
            1,
            title,
            24,
            null,
            chapters,
            Guid.CreateVersion7(),
            TimeProvider.System.GetUtcNow(),
            cancellationToken);
        var messageId = Guid.CreateVersion7();
        await ComplianceDatabase.SendAsync(
            aspire,
            CourseVersionClaimChecks.PublishedType,
            announcement,
            messageId,
            cancellationToken);
        await ComplianceDatabase.WaitUntilHandledAsync(aspire, messageId, cancellationToken);
        await CatalogDatabase.WaitUntilHandledAsync(aspire, messageId, cancellationToken);
        return new Setting(pharmacy, course, title, learner, learnerName, otherName);
    }

    private Task<long> CountAsync(
        Guid pharmacy,
        CancellationToken cancellationToken) =>
        ComplianceDatabase.CountAsync(aspire, InPharmacy, pharmacy, cancellationToken);

    private async Task<List<AssignmentRow>> AssignmentsAsync(
        Guid pharmacy,
        CancellationToken cancellationToken)
    {
        await using var connection = await ComplianceDatabase.OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(
            "select learner_id, course_id, due_date, status from compliance.assignments where pharmacy_id = @id",
            connection);
        command.Parameters.AddWithValue("id", pharmacy);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        List<AssignmentRow> rows = [];
        while (await reader.ReadAsync(cancellationToken))
        {
            var assignmentRow = new AssignmentRow(
                reader.GetGuid(0),
                reader.GetGuid(1),
                reader.GetFieldValue<DateOnly>(2),
                reader.GetString(3));
            rows.Add(assignmentRow);
        }

        return rows;
    }

    private sealed record Setting(
        Guid Pharmacy,
        Guid Course,
        string CourseTitle,
        Guid Learner,
        string LearnerName,
        string OtherName);

    /// <summary>The interrupt a run ended on and the tool call it asks the user to confirm.</summary>
    private sealed record Interruption(
        string InterruptId,
        string CallId,
        string? Name,
        string ArgumentsText,
        JsonObject Arguments);

    private sealed record AssignmentRow(
        Guid LearnerId,
        Guid CourseId,
        DateOnly DueDate,
        string Status);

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

using System.Net;
using Npgsql;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.AssessmentAttempts;
using static SmartSolutionsLab.PharmaTraining.Integration.Tests.AssessmentDatabase;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A submit stores its events, their markers and their announcements in one commit (#676, docs/adr/0016): refused, which a
/// trigger on <c>announced_events</c> does here in the running application, it stores nothing. No sweep of this release
/// reads a marker (#732): it is there for a release before it, beside this one or after a rollback, whose sweeps would
/// announce an event without one a second time.
/// </summary>
[Trait("Module", "Assessment")]
public class AssessmentAnnouncementMarkerTests(AspireFixture aspire)
{
    [Fact]
    public async Task A_submit_whose_announcement_is_refused_stores_nothing_and_a_second_submit_announces_it()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("employee-a");
        var opened = await OpenExaminationAsync(aspire, client, cancellationToken);
        await AttemptAsync(client, opened, Wrong, cancellationToken);
        await AttemptAsync(client, opened, Wrong, cancellationToken);
        await StartAndAnswerAsync(client, opened, Wrong, cancellationToken);
        var before = await EventTypesAsync(aspire, opened.ExaminationId, cancellationToken);

        await using (await KilledAnnouncementsAsync(opened.ExaminationId, cancellationToken))
        {
            using var killed = await SubmitAsync(client, opened.ExaminationId, cancellationToken);
            killed.StatusCode.ShouldBe(
                HttpStatusCode.InternalServerError,
                await killed.Content.ReadAsStringAsync(cancellationToken));
        }

        (await EventTypesAsync(aspire, opened.ExaminationId, cancellationToken)).ShouldBe(before);

        using var submitted = await SubmitAsync(client, opened.ExaminationId, cancellationToken);
        submitted.StatusCode.ShouldBe(
            HttpStatusCode.OK,
            await submitted.Content.ReadAsStringAsync(cancellationToken));
        (await EventTypesAsync(
            aspire,
            opened.ExaminationId,
            cancellationToken))[^2..].ShouldBe(["attempt_submitted", "examination_exhausted"]);
        var exhaustedVersion = await StoredVersionAsync(
            aspire,
            opened.ExaminationId,
            "examination_exhausted",
            cancellationToken);
        (await CountAnnouncedAsync(aspire, opened.ExaminationId, exhaustedVersion - 1, cancellationToken)).ShouldBe(1);
        (await CountAnnouncedAsync(aspire, opened.ExaminationId, exhaustedVersion, cancellationToken)).ShouldBe(1);
    }

    [Fact]
    public async Task A_passing_submit_records_its_announcement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("employee-a");
        var opened = await OpenExaminationAsync(aspire, client, cancellationToken);

        var result = await AttemptAsync(client, opened, Right, cancellationToken);

        result.Outcome.ShouldBe("Passed");
        var version = await StoredVersionAsync(aspire, opened.ExaminationId, "examination_passed", cancellationToken);
        (await CountAnnouncedAsync(aspire, opened.ExaminationId, version, cancellationToken)).ShouldBe(
            1,
            "the submit's commit did not record the announcement it carried");
    }

    [Fact]
    public async Task A_failing_submit_and_a_lock_record_their_announcements()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var client = await aspire.CreateHostClientAsync("employee-a");
        var opened = await OpenExaminationAsync(aspire, client, cancellationToken);

        for (var attempt = 0; attempt < 3; attempt++)
        {
            (await AttemptAsync(client, opened, Wrong, cancellationToken)).Outcome.ShouldBe("Failed");
        }

        var exhaustedVersion = await StoredVersionAsync(
            aspire,
            opened.ExaminationId,
            "examination_exhausted",
            cancellationToken);
        var types = await EventTypesAsync(aspire, opened.ExaminationId, cancellationToken);
        var submittedVersions = types.Select((type, index) => (Type: type, Version: index + 1L)).Where(stored => stored.Type == "attempt_submitted").Select(stored => stored.Version).ToList();
        submittedVersions.Count.ShouldBe(3);
        foreach (var version in submittedVersions.Append(exhaustedVersion))
        {
            (await CountAnnouncedAsync(aspire, opened.ExaminationId, version, cancellationToken)).ShouldBe(
                1,
                $"the submit's commit did not record the announcement of version {version}");
        }
    }

    /// <summary>Starts an attempt and answers each question as <paramref name="choose"/> picks, without submitting it; the attempt's id.</summary>
    private static async Task<Guid> StartAndAnswerAsync(
        HttpClient client,
        Opened opened,
        Func<SentQuestion, IReadOnlyList<Guid>> choose,
        CancellationToken cancellationToken)
    {
        using (var started = await StartAsync(client, opened.ExaminationId, cancellationToken))
        {
            started.StatusCode.ShouldBe(
                HttpStatusCode.Created,
                await started.Content.ReadAsStringAsync(cancellationToken));
        }

        foreach (var question in opened.Definition.Questions)
        {
            using var answered = await AnswerAsync(
                client,
                opened.ExaminationId,
                question.QuestionId,
                choose(question),
                cancellationToken);
            answered.StatusCode.ShouldBe(
                HttpStatusCode.NoContent,
                await answered.Content.ReadAsStringAsync(cancellationToken));
        }

        var examination = await ReadExaminationAsync(client, opened.Completed.SessionId, cancellationToken);
        return examination.CurrentAttempt.ShouldNotBeNull().Id;
    }

    /// <summary>
    /// Refuses every marker of the examination's stream in <c>assessment.announced_events</c> until disposed: the commit that
    /// carries them, with the submit's events and the announcements' envelopes, rolls back. Only that stream is refused, so the other tests of the run go on as before.
    /// </summary>
    private async Task<IAsyncDisposable> KilledAnnouncementsAsync(
        Guid examination,
        CancellationToken cancellationToken)
    {
        var name = $"kill_announcements_{examination:N}";
        await ExecuteAsync(
            $"""
            create function assessment.{name}() returns trigger language plpgsql as $$
            begin
              if new.stream_id = '{examination}' then
                raise exception 'The announcement of stream % was killed (#307).', new.stream_id;
              end if;
              return new;
            end $$;
            create trigger {name} before insert on assessment.announced_events for each row execute function assessment.{name}();
            """,
            cancellationToken);
        return new Revived(() => ExecuteAsync(
            $"drop trigger {name} on assessment.announced_events; drop function assessment.{name}();",
            CancellationToken.None));
    }

    private async Task ExecuteAsync(
        string statement,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(aspire, cancellationToken);
        await using var command = new NpgsqlCommand(statement, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private sealed class Revived(Func<Task> revive) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await revive();
    }
}

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Contracts;
using SmartSolutionsLab.PharmaTraining.Contracts.Learning;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

public class ContentCompletedV1ConsumerTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly AnswerOptionIdentifier Right = AnswerOptionIdentifier.From(Guid.CreateVersion7());
    private static readonly AnswerOptionIdentifier Wrong = AnswerOptionIdentifier.From(Guid.CreateVersion7());
    private static readonly QuestionVersionIdentifier Question = QuestionVersionIdentifier.From(Guid.CreateVersion7());

    private readonly InMemoryAssessmentAggregateStore examinations = new();
    private readonly InMemoryHandledContentCompletions handled;
    private readonly FakeTimeProvider time = new(Start);
    private readonly FakeLogger<ContentCompletedV1Consumer> logger = new();

    public ContentCompletedV1ConsumerTests()
    {
        handled = new InMemoryHandledContentCompletions(examinations);
    }

    [Fact]
    public async Task The_first_completion_of_a_session_opens_its_examination_unlocked()
    {
        var completed = Completed();

        await HandleAsync(completed);

        var examination = await LoadAsync(completed);
        examination.Status.ShouldBe(ExaminationStatus.Unlocked);
        examination.Session.ShouldBe(LearningSessionIdentifier.From(completed.SessionId));
        examination.Learner.ShouldBe(PersonIdentifier.From(completed.PersonId));
        examination.Course.ShouldBe(CourseIdentifier.From(completed.CourseId));
        examination.CourseVersion.ShouldBe(CourseVersionIdentifier.From(completed.CourseVersionId));
        Stream(completed).ShouldHaveSingleItem().ShouldBeOfType<ExaminationOpened>().OpenedAt.ShouldBe(Timestamp.From(Start));
        handled.Handled.ShouldHaveSingleItem().EventIdentifier.Value.ShouldBe(completed.Metadata.EventIdentifier);
    }

    [Fact]
    public async Task The_examination_is_stored_under_the_id_derived_from_the_session()
    {
        var completed = Completed();

        await HandleAsync(completed);

        examinations.Streams.Keys.ShouldHaveSingleItem().ShouldBe(ExaminationIdentifier.For(LearningSessionIdentifier.From(completed.SessionId)).Value);
        (await LoadAsync(completed)).Id.ShouldBe(ExaminationIdentifier.For(LearningSessionIdentifier.From(completed.SessionId)));
    }

    [Fact]
    public async Task The_same_completion_delivered_again_changes_nothing()
    {
        var completed = Completed();
        await HandleAsync(completed);

        await HandleAsync(completed);

        Stream(completed).ShouldHaveSingleItem().ShouldBeOfType<ExaminationOpened>();
        handled.Handled.ShouldHaveSingleItem();
        handled.Commits.ShouldBe(1);
    }

    [Fact]
    public async Task The_same_completion_delivered_again_after_exhaustion_does_not_unlock()
    {
        var completed = Completed();
        await HandleAsync(completed);
        await ExhaustAsync(completed);

        // A redelivery, or a replay of the dead-lettered event, must not grant three attempts the learner did not earn.
        await HandleAsync(completed);

        Stream(completed)[^1].ShouldBeOfType<ExaminationExhausted>();
        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Exhausted);
    }

    [Fact]
    public async Task A_replay_of_a_completion_older_than_the_exhaustion_does_not_unlock_even_without_its_marker()
    {
        var completed = Completed();
        await HandleAsync(completed);
        time.Advance(TimeSpan.FromHours(1));
        await ExhaustAsync(completed);

        // ADR 0012's window: the marker's commit failed on every retry, and the dead letter is replayed later.
        handled.Forget(completed.Metadata.EventIdentifier);
        await HandleAsync(completed);

        Stream(completed)[^1].ShouldBeOfType<ExaminationExhausted>();
        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Exhausted);
        handled.Handled.Count(row => row.EventIdentifier.Value == completed.Metadata.EventIdentifier).ShouldBe(1);
    }

    [Fact]
    public async Task A_completion_published_at_the_instant_of_the_exhaustion_does_not_unlock()
    {
        var completed = Completed();
        await HandleAsync(completed);
        time.Advance(TimeSpan.FromHours(1));
        await ExhaustAsync(completed);

        await HandleAsync(completed with { Metadata = new EventMetadata(Guid.CreateVersion7(), Start.AddHours(1)) });

        Stream(completed)[^1].ShouldBeOfType<ExaminationExhausted>();
        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Exhausted);
    }

    [Fact]
    public async Task A_completion_published_after_the_exhaustion_unlocks_even_if_it_arrives_late()
    {
        var completed = Completed();
        await HandleAsync(completed);
        time.Advance(TimeSpan.FromHours(1));
        await ExhaustAsync(completed);
        var next = completed with
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), Start.AddHours(1).AddSeconds(1))
        };
        time.Advance(TimeSpan.FromDays(30));

        await HandleAsync(next);

        Stream(completed)[^1].ShouldBeOfType<ExaminationUnlocked>().UnlockedAt.ShouldBe(Timestamp.From(Start.AddHours(1).AddDays(30)));
        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Unlocked);
    }

    [Fact]
    public async Task A_new_completion_after_exhaustion_unlocks_three_new_attempts()
    {
        var completed = Completed();
        await HandleAsync(completed);
        await ExhaustAsync(completed);
        time.Advance(TimeSpan.FromDays(2));

        await HandleAsync(Again(completed));

        Stream(completed)[^1].ShouldBeOfType<ExaminationUnlocked>().UnlockedAt.ShouldBe(Timestamp.From(Start.AddDays(2)));
        var examination = await LoadAsync(completed);
        examination.Status.ShouldBe(ExaminationStatus.Unlocked);
        (examination.StartAttempt(
            AttemptIdentifier.New(),
            [Question],
            Timestamp.From(time.GetUtcNow())) is AttemptIdentifier).ShouldBeTrue();
        examination.Attempts[^1].Number.ShouldBe(AttemptNumber.First);
        handled.Handled.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_completion_for_an_unlocked_or_passed_examination_raises_nothing()
    {
        var unlocked = Completed();
        await HandleAsync(unlocked);
        var passed = Completed();
        await HandleAsync(passed);
        await PassAsync(passed);
        var unlockedEvents = Stream(unlocked).Count;
        var passedEvents = Stream(passed).Count;

        await HandleAsync(Again(unlocked));
        await HandleAsync(Again(passed));

        Stream(unlocked).Count.ShouldBe(unlockedEvents);
        Stream(passed).Count.ShouldBe(passedEvents);
        (await LoadAsync(unlocked)).Status.ShouldBe(ExaminationStatus.Unlocked);
        (await LoadAsync(passed)).Status.ShouldBe(ExaminationStatus.Passed);
        handled.Handled.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData(-60)]
    [InlineData(0)]
    public async Task A_completion_not_after_the_exhaustion_logs_one_warning_naming_the_examination_the_event_and_the_session(int minutesFromExhaustion)
    {
        var completed = Completed();
        await HandleAsync(completed);
        time.Advance(TimeSpan.FromHours(1));
        await ExhaustAsync(completed);
        var stale = completed with
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), Start.AddHours(1).AddMinutes(minutesFromExhaustion))
        };

        await HandleAsync(stale);

        // If clock skew ever strands a learner after an exhaustion, it shows in the logs (docs/adr/0012): ids only.
        var warning = logger.Collector.GetSnapshot().Where(record => record.Level >= LogLevel.Warning).ShouldHaveSingleItem();
        warning.Level.ShouldBe(LogLevel.Warning);
        warning.GetStructuredStateValue("Examination").ShouldBe(ExaminationIdentifier.For(LearningSessionIdentifier.From(completed.SessionId)).Value.ToString());
        warning.GetStructuredStateValue("EventIdentifier").ShouldBe(stale.Metadata.EventIdentifier.ToString());
        warning.GetStructuredStateValue("Session").ShouldBe(completed.SessionId.ToString());
        warning.Message.ShouldNotContain(completed.PersonId.ToString(), Case.Insensitive);
        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Exhausted);
    }

    [Fact]
    public async Task A_completion_that_opens_or_unlocks_the_examination_logs_no_warning()
    {
        var completed = Completed();
        await HandleAsync(completed);
        await ExhaustAsync(completed);
        time.Advance(TimeSpan.FromDays(2));

        await HandleAsync(Again(completed));

        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Unlocked);
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task An_old_completion_for_an_examination_unlocked_since_its_exhaustion_logs_no_warning()
    {
        var completed = Completed();
        await HandleAsync(completed);
        time.Advance(TimeSpan.FromHours(1));
        await ExhaustAsync(completed);
        time.Advance(TimeSpan.FromHours(1));
        await HandleAsync(Again(completed));

        // Older than the exhaustion, but nobody is stranded: the examination is unlocked already.
        await HandleAsync(completed with { Metadata = new EventMetadata(Guid.CreateVersion7(), Start) });

        (await LoadAsync(completed)).Status.ShouldBe(ExaminationStatus.Unlocked);
        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task A_redelivery_after_the_exhaustion_logs_no_warning()
    {
        var completed = Completed();
        await HandleAsync(completed);
        await ExhaustAsync(completed);

        // Its marker stops it before anything is loaded: it is a duplicate, not a completion refused for its age.
        await HandleAsync(completed);

        logger.Collector.GetSnapshot().ShouldNotContain(record => record.Level >= LogLevel.Warning);
    }

    [Theory]
    [InlineData("another learner")]
    [InlineData("another course")]
    [InlineData("another version")]
    public async Task A_completion_naming_another_learner_or_version_for_a_known_session_is_refused(string mismatch)
    {
        var completed = Completed();
        await HandleAsync(completed);
        await ExhaustAsync(completed);
        var other = Again(completed) switch
        {
            var again when mismatch == "another learner" => again with { PersonId = Guid.CreateVersion7() },
            var again when mismatch == "another course" => again with { CourseId = Guid.CreateVersion7() },
            var again when mismatch == "another version" => again with { CourseVersionId = Guid.CreateVersion7() },
            _ => throw new InvalidOperationException($"{mismatch} is no mismatch this test knows."),
        };

        await Should.ThrowAsync<GuardException>(() => HandleAsync(other));

        Stream(completed)[^1].ShouldBeOfType<ExaminationExhausted>();
        handled.Handled.ShouldHaveSingleItem().EventIdentifier.Value.ShouldBe(completed.Metadata.EventIdentifier);
    }

    [Theory]
    [InlineData(nameof(ContentCompletedV1.SessionId))]
    [InlineData(nameof(ContentCompletedV1.PersonId))]
    [InlineData(nameof(ContentCompletedV1.CourseId))]
    [InlineData(nameof(ContentCompletedV1.CourseVersionId))]
    [InlineData(nameof(EventMetadata.EventIdentifier))]
    [InlineData(nameof(EventMetadata.OccurredAt))]
    public async Task A_completion_with_an_empty_id_or_instant_is_refused_by_the_field(string field)
    {
        var completed = Completed();
        var malformed = field switch
        {
            nameof(ContentCompletedV1.SessionId) => completed with { SessionId = Guid.Empty },
            nameof(ContentCompletedV1.PersonId) => completed with { PersonId = Guid.Empty },
            nameof(ContentCompletedV1.CourseId) => completed with { CourseId = Guid.Empty },
            nameof(ContentCompletedV1.CourseVersionId) => completed with { CourseVersionId = Guid.Empty },
            nameof(EventMetadata.EventIdentifier) => completed with { Metadata = new EventMetadata(Guid.Empty, Start) },
            nameof(EventMetadata.OccurredAt) => completed with
            {
                Metadata = new EventMetadata(Guid.CreateVersion7(), default)
            },
            _ => throw new InvalidOperationException($"{field} is no id of the event."),
        };

        var refused = await Should.ThrowAsync<GuardException>(() => HandleAsync(malformed));

        refused.ParamName.ShouldBe(field);
        examinations.Streams.ShouldBeEmpty();
        handled.Handled.ShouldBeEmpty();
        handled.Commits.ShouldBe(0);
    }

    [Fact]
    public async Task A_first_completion_with_an_empty_event_identifier_does_not_swallow_a_second_for_another_session()
    {
        var first = Completed() with { Metadata = new EventMetadata(Guid.Empty, Start) };
        var second = Completed() with { Metadata = new EventMetadata(Guid.Empty, Start) };
        await DeliverIgnoringRefusalAsync(first);

        // Had the first been recorded under the empty identifier, the second would be dropped as already handled.
        var refused = await Should.ThrowAsync<GuardException>(() => HandleAsync(second));

        refused.ParamName.ShouldBe(nameof(EventMetadata.EventIdentifier));
        examinations.Streams.ShouldNotContainKey(ExaminationIdentifier.For(LearningSessionIdentifier.From(second.SessionId)).Value);
    }

    [Fact]
    public async Task A_commit_that_fails_after_the_unlock_was_saved_records_nothing_and_its_retry_unlocks_once()
    {
        var completed = Completed();
        await HandleAsync(completed);
        await ExhaustAsync(completed);
        time.Advance(TimeSpan.FromDays(2));
        var again = Again(completed);
        handled.ThrowOnNextCommit();

        await Should.ThrowAsync<InvalidOperationException>(() => HandleAsync(again));

        // The stream is saved first: the unlock is stored, but the identifier is not recorded.
        Stream(completed)[^1].ShouldBeOfType<ExaminationUnlocked>();
        handled.Handled.ShouldNotContain(row => row.EventIdentifier.Value == again.Metadata.EventIdentifier);

        // Wolverine retries the message: it finds the unlocked stream, unlocks nothing more and records the identifier.
        await HandleAsync(again);

        Stream(completed).OfType<ExaminationUnlocked>().ShouldHaveSingleItem();
        handled.Handled.Count(row => row.EventIdentifier.Value == again.Metadata.EventIdentifier).ShouldBe(1);
    }

    private static ContentCompletedV1 Completed() =>
        new(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7())
        {
            Metadata = new EventMetadata(Guid.CreateVersion7(), Start),
        };

    /// <summary>Learning completed the same session's content once more: the same session, another event, published now, by the fake clock.</summary>
    private ContentCompletedV1 Again(ContentCompletedV1 completed) =>
        completed with { Metadata = new EventMetadata(Guid.CreateVersion7(), time.GetUtcNow()) };

    private static TestDefinition DefinitionFor(ContentCompletedV1 completed)
    {
        IReadOnlyList<DefinedQuestion> questions =
        [
            new DefinedQuestion(Question, ChapterIdentifier.From(Guid.CreateVersion7()), [Right, Wrong], [Right]),
        ];

        return new(
            CourseVersionIdentifier.From(completed.CourseVersionId),
            questions,
            ScorePercent.From(100),
            AttemptNumber.From(3));
    }

    private Task HandleAsync(ContentCompletedV1 completed) =>
        new ContentCompletedV1Consumer(examinations, handled, handled, time, logger).HandleAsync(
            completed,
            TestContext.Current.CancellationToken);

    private async Task DeliverIgnoringRefusalAsync(ContentCompletedV1 completed)
    {
        try
        {
            await HandleAsync(completed);
        }
        catch (GuardException)
        {
            // Refused or not, what matters is what the next delivery finds.
        }
    }

    private List<IDomainEvent> Stream(ContentCompletedV1 completed) =>
        examinations.Streams[ExaminationIdentifier.For(LearningSessionIdentifier.From(completed.SessionId)).Value];

    private async Task<Examination> LoadAsync(ContentCompletedV1 completed)
    {
        var loaded = await examinations.LoadAsync<Examination>(
            ExaminationIdentifier.For(LearningSessionIdentifier.From(completed.SessionId)),
            TestContext.Current.CancellationToken);
        return loaded.ShouldNotBeNull("the session's examination is stored");
    }

    /// <summary>Three failed attempts through the domain, saved: the examination is exhausted.</summary>
    private async Task ExhaustAsync(ContentCompletedV1 completed)
    {
        var examination = await LoadAsync(completed);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            Submit(examination, DefinitionFor(completed), Wrong).ShouldBe(AttemptOutcome.Failed);
        }

        examination.Status.ShouldBe(ExaminationStatus.Exhausted);
        await examinations.StoreAsync(examination);
    }

    private async Task PassAsync(ContentCompletedV1 completed)
    {
        var examination = await LoadAsync(completed);
        Submit(examination, DefinitionFor(completed), Right).ShouldBe(AttemptOutcome.Passed);
        await examinations.StoreAsync(examination);
    }

    private AttemptOutcome Submit(
        Examination examination,
        TestDefinition definition,
        AnswerOptionIdentifier chosen)
    {
        var now = Timestamp.From(time.GetUtcNow());
        (examination.StartAttempt(AttemptIdentifier.New(), [Question], now) is AttemptIdentifier).ShouldBeTrue();
        (examination.Answer(Question, [chosen], Answerables.Of(definition), now) is Unit).ShouldBeTrue();
        return examination.Submit(definition, now) is AttemptOutcome outcome
            ? outcome
            : throw new InvalidOperationException("The examination refused the submit.");
    }
}

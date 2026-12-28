using System.Text;
using JasperFx;
using Marten;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations.Events;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

/// <summary>
/// Every examination event is stored forever and read back by Marten's own serializer, configured by
/// ModuleEventStore.Configure exactly as the host configures it: each must come back equal, its lists element by element.
/// </summary>
public class ExaminationEventSerialisationTests
{
    private static readonly Timestamp At = Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
    private static readonly ExaminationIdentifier Examination = ExaminationIdentifier.New();
    private static readonly LearningSessionIdentifier Session = LearningSessionIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Learner = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly CourseIdentifier Course = CourseIdentifier.From(Guid.CreateVersion7());
    private static readonly CourseVersionIdentifier Version = CourseVersionIdentifier.From(Guid.CreateVersion7());
    private static readonly AttemptIdentifier Attempt = AttemptIdentifier.New();

    [Theory]
    [InlineData(nameof(ExaminationOpened))]
    [InlineData(nameof(ExaminationUnlocked))]
    [InlineData(nameof(AttemptStarted))]
    [InlineData(nameof(QuestionAnswered))]
    [InlineData(nameof(AttemptSubmitted))]
    [InlineData(nameof(ExaminationPassed))]
    [InlineData(nameof(ExaminationExhausted))]
    public void Every_examination_event_survives_the_event_stores_serialisation(string name)
    {
        var stored = Event(name);
        var serializer = EventStoreSerializer();

        var json = serializer.ToJson(stored);
        var read = (IDomainEvent)serializer.FromJson(stored.GetType(), new MemoryStream(Encoding.UTF8.GetBytes(json)));

        read.ShouldBeOfType(stored.GetType());
        WithStoredLists(read, stored).ShouldBe(stored, json);
    }

    private static IDomainEvent Event(string name) =>
        name switch
        {
            nameof(ExaminationOpened) => new ExaminationOpened(Examination, Session, Learner, Course, Version, At),
            nameof(ExaminationUnlocked) => new ExaminationUnlocked(Examination, At),
            nameof(AttemptStarted) => new AttemptStarted(
                Examination,
                Attempt,
                AttemptNumber.From(2),
                [NewQuestion(), NewQuestion()],
                At),
            nameof(QuestionAnswered) => new QuestionAnswered(
                Examination,
                Attempt,
                NewQuestion(),
                [NewOption(), NewOption()],
                At),
            nameof(AttemptSubmitted) => new AttemptSubmitted(
                Examination,
                Attempt,
                ScorePercent.From(66),
                AttemptOutcome.Failed,
                [NewChapter(), NewChapter()],
                At),
            nameof(ExaminationPassed) => new ExaminationPassed(
                Examination,
                Session,
                Learner,
                Course,
                Version,
                Attempt,
                ScorePercent.From(100),
                At),
            nameof(ExaminationExhausted) => new ExaminationExhausted(
                Examination,
                Session,
                Learner,
                Version,
                [NewChapter(), NewChapter()],
                At),
            _ => throw new InvalidOperationException($"{name} is no examination event."),
        };

    /// <summary>
    /// A record compares a list by reference: each list read back is compared element by element, then replaced by the
    /// stored one, so the record's own equality compares every other member.
    /// </summary>
    private static IDomainEvent WithStoredLists(
        IDomainEvent read,
        IDomainEvent stored) =>
        (read, stored) switch
        {
            (AttemptStarted started, AttemptStarted original) => Same(
                started.Questions,
                original.Questions,
                started with { Questions = original.Questions }),
            (QuestionAnswered answered, QuestionAnswered original) => Same(
                answered.Chosen,
                original.Chosen,
                answered with { Chosen = original.Chosen }),
            (AttemptSubmitted submitted, AttemptSubmitted original) => Same(
                submitted.FailedChapters,
                original.FailedChapters,
                submitted with { FailedChapters = original.FailedChapters }),
            (ExaminationExhausted exhausted, ExaminationExhausted original) => Same(
                exhausted.FailedChapters,
                original.FailedChapters,
                exhausted with { FailedChapters = original.FailedChapters }),
            _ => read,
        };

    private static IDomainEvent Same<T>(
        IReadOnlyList<T> read,
        IReadOnlyList<T> stored,
        IDomainEvent withStoredList)
    {
        read.ShouldBe(stored);
        return withStoredList;
    }

    /// <summary>Marten's serializer as the host's store has it; nothing connects to the database.</summary>
    private static ISerializer EventStoreSerializer()
    {
        var store = ModuleEventStore.Of(typeof(AssessmentAggregateStore).Assembly).ShouldNotBeNull();
        var options = new StoreOptions();
        store.Configure(options, "Host=localhost;Database=unused", AutoCreate.None);
        return options.Serializer();
    }

    private static QuestionVersionIdentifier NewQuestion() => QuestionVersionIdentifier.From(Guid.CreateVersion7());

    private static AnswerOptionIdentifier NewOption() => AnswerOptionIdentifier.From(Guid.CreateVersion7());

    private static ChapterIdentifier NewChapter() => ChapterIdentifier.From(Guid.CreateVersion7());
}

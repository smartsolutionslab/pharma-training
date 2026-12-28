using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.AnswerQuestion;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.StartAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Commands.SubmitAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetAttemptResult;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetCurrentAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationBySession;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetStartedAttempt;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Attempts;

/// <summary>
/// One learner's examination of one learning session on version V, and the use cases that work on it, over the
/// module's streams, its copy of V's test and its outbox in memory. V's test passes at 80 % and allows three attempts:
/// Q1 is single choice in chapter Hygiene with A right and D wrong; Q2 is multiple choice in chapter Gloves with B and
/// C right and E wrong. Two questions, so one wrong answer scores 50 %.
/// </summary>
internal sealed class AttemptFixture
{
    public const string Q1Text = "Ist Händewaschen vor dem Herstellen Pflicht?";
    public const string Q2Text = "Was gehört zur Schutzkleidung?";

    public static readonly DateTimeOffset Now = new(2027, 3, 1, 9, 0, 0, TimeSpan.Zero);

    public static readonly ChapterIdentifier Hygiene = ChapterIdentifier.From(Guid.CreateVersion7());
    public static readonly ChapterIdentifier Gloves = ChapterIdentifier.From(Guid.CreateVersion7());
    public static readonly QuestionVersionIdentifier Q1 = QuestionVersionIdentifier.From(Guid.CreateVersion7());
    public static readonly QuestionVersionIdentifier Q2 = QuestionVersionIdentifier.From(Guid.CreateVersion7());
    public static readonly AnswerOptionIdentifier A = NewOption();
    public static readonly AnswerOptionIdentifier D = NewOption();
    public static readonly AnswerOptionIdentifier B = NewOption();
    public static readonly AnswerOptionIdentifier C = NewOption();
    public static readonly AnswerOptionIdentifier E = NewOption();

    public AttemptFixture()
    {
        Store = new InMemoryAssessmentAggregateStore(Steps);
        Announced = new InMemoryAnnouncedEvents(Steps);
        UnitOfWork = new RecordingAssessmentUnitOfWork(Steps, Store, Announced);
        Views = new InMemoryExaminationViews(Store);
    }

    public List<string> Steps { get; } = [];

    public FakeTimeProvider Time { get; } = new(Now);

    /// <summary>What the start and the submit logged.</summary>
    public FakeLogCollector Log { get; } = new();

    public InMemoryAssessmentAggregateStore Store { get; }

    public InMemoryTestDefinitionCopies Copies { get; } = new();

    /// <summary>The examinations' views over <see cref="Store"/>'s streams, as the inline projection keeps them.</summary>
    public InMemoryExaminationViews Views { get; }

    public RecordingAssessmentUnitOfWork UnitOfWork { get; }

    /// <summary>The markers of the passes the submits announced (#277), in the shared steps.</summary>
    public InMemoryAnnouncedEvents Announced { get; }

    /// <summary>The saves since the examination was opened or last changed outside the use cases.</summary>
    public int Saves => Steps.Count(step => step == InMemoryAssessmentAggregateStore.Saved);

    public CourseIdentifier Course { get; } = CourseIdentifier.From(Guid.CreateVersion7());

    public CourseVersionIdentifier Version { get; } = CourseVersionIdentifier.From(Guid.CreateVersion7());

    public LearningSessionIdentifier Session { get; } = LearningSessionIdentifier.From(Guid.CreateVersion7());

    public PersonIdentifier Learner { get; } = PersonIdentifier.From(Guid.CreateVersion7());

    public ExaminationIdentifier Examination => ExaminationIdentifier.For(Session);

    public static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>V's test as the domain scores it, written out by hand: arranging a passed or exhausted examination needs no mapping of the copy.</summary>
    public TestDefinition Definition
    {
        get
        {
            IReadOnlyList<DefinedQuestion> questions =
            [
                new DefinedQuestion(Q1, Hygiene, [A, D], [A]),
                new DefinedQuestion(Q2, Gloves, [B, C, E], [B, C]),
            ];

            return new(Version, questions, ScorePercent.From(80), AttemptNumber.From(3));
        }
    }

    /// <summary>V's test as Assessment copied it from Editorial, solutions included; its lists out of position order, as a store may hold them.</summary>
    public TestDefinitionCopy Copy() =>
        new()
        {
            CourseVersionId = Version,
            CourseId = Course,
            PassingScorePercent = ScorePercent.From(80),
            MaxAttempts = AttemptNumber.From(3),
            Questions =
            [
                new TestQuestionCopy
                {
                    CourseVersionId = Version,
                    QuestionId = Q2,
                    Position = CopyPosition.From(2),
                    ChapterId = Gloves,
                    Type = TestQuestionType.MultipleChoice,
                    Text = QuestionText.From(Q2Text),
                    Options =
                    [
                        OptionCopy(Q2, E, 3, "Schmuck", isCorrect: false),
                        OptionCopy(Q2, B, 1, "Handschuhe", isCorrect: true),
                        OptionCopy(Q2, C, 2, "Kittel", isCorrect: true),
                    ],
                },
                new TestQuestionCopy
                {
                    CourseVersionId = Version,
                    QuestionId = Q1,
                    Position = CopyPosition.From(1),
                    ChapterId = Hygiene,
                    Type = TestQuestionType.SingleChoice,
                    Text = QuestionText.From(Q1Text),
                    Options =
                    [
                        OptionCopy(Q1, D, 2, "Nein", isCorrect: false),
                        OptionCopy(Q1, A, 1, "Ja", isCorrect: true),
                    ],
                },
            ],
        };

    public static string TextOf(AnswerOptionIdentifier option) =>
        option == A ? "Ja" : option == D ? "Nein" : option == B ? "Handschuhe" : option == C ? "Kittel" : "Schmuck";

    /// <summary>The examination opened for the learner, as ContentCompletedV1 opens it, with V's copy stored unless it has not arrived yet; the steps start counting after it.</summary>
    public async Task OpenAsync(bool withDefinition = true)
    {
        if (withDefinition)
        {
            Copies.Definitions.Add(Copy());
        }

        await Store.StoreAsync(Domain.Examinations.Examination.Open(
            Examination,
            Session,
            Learner,
            Course,
            Version,
            Timestamp.From(Now)));
        Steps.Clear();
    }

    /// <summary>Stores what the domain does to the examination outside the use cases under test, such as a whole earlier attempt.</summary>
    public async Task ChangeAsync(Action<Examination> change)
    {
        var examination = (await Store.LoadAsync<Examination>(Examination, Token)).ShouldNotBeNull();
        change(examination);
        await Store.StoreAsync(examination);
        Steps.Clear();
    }

    /// <summary>A whole attempt through the domain: started in the copy's order, each question answered as given, submitted.</summary>
    public Task AttemptThroughTheDomainAsync(
        IReadOnlyList<AnswerOptionIdentifier> q1,
        IReadOnlyList<AnswerOptionIdentifier> q2) =>
        ChangeAsync(examination =>
        {
            (examination.StartAttempt(
                AttemptIdentifier.New(),
                [Q1, Q2],
                Timestamp.From(Now)) is AttemptIdentifier).ShouldBeTrue();
            (examination.Answer(Q1, q1, Answerables.Of(Definition), Timestamp.From(Now)) is Unit).ShouldBeTrue();
            (examination.Answer(Q2, q2, Answerables.Of(Definition), Timestamp.From(Now)) is Unit).ShouldBeTrue();
            (examination.Submit(Definition, Timestamp.From(Now)) is AttemptOutcome).ShouldBeTrue();
        });

    /// <summary>The fixture's stores and clock as the host's container holds them, for the use cases a real dispatcher resolves.</summary>
    public IServiceCollection Register(IServiceCollection services)
    {
        services.AddSingleton<IAssessmentAggregateStore>(Store);
        services.AddSingleton<ITestDefinitionCopies>(Copies);
        services.AddSingleton<IAssessmentUnitOfWork>(UnitOfWork);
        services.AddSingleton<IExaminationViews>(Views);
        services.AddSingleton<TimeProvider>(Time);
        return services;
    }

    public IReadOnlyList<IDomainEvent> Stream() => Store.Streams[Examination.Value];

    public Task<Result<AttemptIdentifier>> StartAsync(
        PersonIdentifier? by = null,
        ExaminationIdentifier? examination = null) =>
        new StartAttemptHandler(
            Store,
            Copies,
            UnitOfWork,
            Time,
            new FakeLogger<StartAttemptHandler>(Log)).HandleAsync(
            new StartAttempt(examination ?? Examination, by ?? Learner),
            Token);

    public Task<Result<Unit>> AnswerAsync(
        QuestionVersionIdentifier question,
        params AnswerOptionIdentifier[] chosen) =>
        AnswerAsync(Learner, question, chosen);

    public Task<Result<Unit>> AnswerAsync(
        PersonIdentifier by,
        QuestionVersionIdentifier question,
        params AnswerOptionIdentifier[] chosen) =>
        new AnswerQuestionHandler(Store, Copies, UnitOfWork, Time).HandleAsync(
            new AnswerQuestion(Examination, by, question, chosen),
            Token);

    public Task<Result<AttemptIdentifier>> SubmitAsync(PersonIdentifier? by = null) =>
        new SubmitAttemptHandler(
            Store,
            Copies,
            UnitOfWork,
            Announced,
            Time,
            new FakeLogger<SubmitAttemptHandler>(Log)).HandleAsync(
            new SubmitAttempt(Examination, by ?? Learner),
            Token);

    public Task<Result<AssessmentExaminationDto>> BySessionAsync(
        Guid? session = null,
        Guid? by = null) =>
        new GetExaminationBySessionHandler(Store, Copies).HandleAsync(
            new GetExaminationBySession(
                LearningSessionIdentifier.From(session ?? Session.Value),
                PersonIdentifier.From(by ?? Learner.Value)),
            Token);

    public Task<Result<AssessmentAttemptDto>> CurrentAttemptAsync(Guid? by = null) =>
        new GetCurrentAttemptHandler(Store, Copies).HandleAsync(
            new GetCurrentAttempt(Examination, PersonIdentifier.From(by ?? Learner.Value)),
            Token);

    public Task<Result<AssessmentStartedAttemptDto>> StartedAttemptAsync(
        AttemptIdentifier attempt,
        Guid? by = null) =>
        new GetStartedAttemptHandler(Views, Store, Copies).HandleAsync(
            new GetStartedAttempt(Examination, attempt, PersonIdentifier.From(by ?? Learner.Value)),
            Token);

    public Task<Result<AssessmentAttemptResultDto>> ResultAsync(
        AttemptIdentifier attempt,
        Guid? by = null) =>
        new GetAttemptResultHandler(Store, Copies).HandleAsync(
            new GetAttemptResult(Examination, attempt, PersonIdentifier.From(by ?? Learner.Value)),
            Token);

    /// <summary>Starts an attempt, answers Q1 and Q2 as given and submits it, all through the use cases; the submit's result.</summary>
    public async Task<Result<AttemptIdentifier>> AttemptAsync(
        AnswerOptionIdentifier[] q1,
        AnswerOptionIdentifier[] q2)
    {
        ((await StartAsync()) is AttemptIdentifier).ShouldBeTrue();
        ((await AnswerAsync(Q1, q1)) is Unit).ShouldBeTrue();
        ((await AnswerAsync(Q2, q2)) is Unit).ShouldBeTrue();
        return await SubmitAsync();
    }

    private static AnswerOptionIdentifier NewOption() => AnswerOptionIdentifier.From(Guid.CreateVersion7());

    private TestOptionCopy OptionCopy(
        QuestionVersionIdentifier question,
        AnswerOptionIdentifier option,
        int position,
        string text,
        bool isCorrect) =>
        new()
        {
            CourseVersionId = Version,
            QuestionId = question,
            OptionId = option,
            Position = CopyPosition.From(position),
            Text = OptionText.From(text),
            IsCorrect = Correctness.From(isCorrect),
        };
}

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>One run through the test, an entity of its <see cref="Examination"/>. Questions are shuffled per attempt; the order is stored.</summary>
public sealed class TestAttempt
{
    private readonly Dictionary<QuestionVersionIdentifier, IReadOnlyList<AnswerOptionIdentifier>> answers = [];

    internal TestAttempt(
        AttemptIdentifier id,
        AttemptNumber number,
        IReadOnlyList<QuestionVersionIdentifier> questions)
    {
        Id = id;
        Number = number;
        Questions = questions;
    }

    public AttemptIdentifier Id { get; }

    public AttemptNumber Number { get; }

    public IReadOnlyList<QuestionVersionIdentifier> Questions { get; }

    /// <summary>Open, or closed with the result.</summary>
    public AttemptState State { get; private set; } = new AttemptOpen();

    /// <summary>The learner's last answer to each question answered so far.</summary>
    public IReadOnlyDictionary<QuestionVersionIdentifier, IReadOnlyList<AnswerOptionIdentifier>> Answers => answers;

    /// <summary>The chapters of the questions this attempt got wrong, once submitted; none before.</summary>
    public IReadOnlyList<ChapterIdentifier> FailedChapters => State is AttemptClosed closed ? closed.FailedChapters : [];

    internal void Answer(
        QuestionVersionIdentifier question,
        IReadOnlyList<AnswerOptionIdentifier> chosen) => answers[question] = chosen;

    internal void Close(
        ScorePercent score,
        AttemptOutcome outcome,
        IReadOnlyList<ChapterIdentifier> failedChapters) => State = new AttemptClosed(score, outcome, failedChapters);
}

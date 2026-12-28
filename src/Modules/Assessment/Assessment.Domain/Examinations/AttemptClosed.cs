namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>The attempt was submitted, with its score and the chapters of the questions it got wrong.</summary>
public sealed record AttemptClosed(
    ScorePercent Score,
    AttemptOutcome Outcome,
    IReadOnlyList<ChapterIdentifier> FailedChapters) : AttemptState;

using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>An attempt of a <see cref="ViewedExamination"/>: its questions in their stored order and the learner's last answer to each.</summary>
public sealed record ViewedAttempt(
    AttemptIdentifier Id,
    AttemptNumber Number,
    IReadOnlyList<QuestionVersionIdentifier> Questions,
    IReadOnlyDictionary<QuestionVersionIdentifier, IReadOnlyList<AnswerOptionIdentifier>> Answers);

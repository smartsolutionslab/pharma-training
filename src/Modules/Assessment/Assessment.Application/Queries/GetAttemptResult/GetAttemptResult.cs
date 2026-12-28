using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetAttemptResult;

/// <summary>A submitted attempt's result of the learner's own examination: the score, the outcome and the chapters to repeat, never a solution.</summary>
public sealed record GetAttemptResult(
    ExaminationIdentifier ExaminationId,
    AttemptIdentifier AttemptId,
    PersonIdentifier Learner) : IQuery<Result<AssessmentAttemptResultDto>>;

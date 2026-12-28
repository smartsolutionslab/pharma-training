using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetCurrentAttempt;

/// <summary>The open attempt of the learner's own examination, as its client shows it.</summary>
public sealed record GetCurrentAttempt(
    ExaminationIdentifier ExaminationId,
    PersonIdentifier Learner) : IQuery<Result<AssessmentAttemptDto>>;

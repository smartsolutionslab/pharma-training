using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetStartedAttempt;

/// <summary>
/// The attempt a start just created, by its id, whether or not it is still open, and the examination's session: what
/// the start answers (#697). Another person's examination is not found, like an unknown one.
/// </summary>
public sealed record GetStartedAttempt(
    ExaminationIdentifier ExaminationId,
    AttemptIdentifier AttemptId,
    PersonIdentifier Learner) : IQuery<Result<AssessmentStartedAttemptDto>>;

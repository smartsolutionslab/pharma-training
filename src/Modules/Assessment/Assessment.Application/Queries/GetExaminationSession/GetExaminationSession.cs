using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationSession;

/// <summary>The learning session of the learner's own examination, by which the client reads it; another person's is not found.</summary>
public sealed record GetExaminationSession(
    ExaminationIdentifier ExaminationId,
    PersonIdentifier Learner) : IQuery<Result<LearningSessionIdentifier>>;

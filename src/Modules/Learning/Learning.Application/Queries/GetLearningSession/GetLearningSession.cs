using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Queries.GetLearningSession;

/// <summary>The learner's own session with its chapters in reading order; another person's is not found.</summary>
public sealed record GetLearningSession(
    LearningSessionIdentifier Id,
    PersonIdentifier Learner) : IQuery<Result<LearningSessionDto>>;

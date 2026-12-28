using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Queries.GetExaminationBySession;

/// <summary>The learner's own examination of a learning session; another person's is not found.</summary>
public sealed record GetExaminationBySession(
    LearningSessionIdentifier SessionId,
    PersonIdentifier Learner) : IQuery<Result<AssessmentExaminationDto>>;

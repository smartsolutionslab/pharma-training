using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>An answer option of a copied test question, at its 1-based position, with its correctness. For scoring only.</summary>
public sealed class TestOptionCopy
{
    public required CourseVersionIdentifier CourseVersionId { get; set; }

    public required QuestionVersionIdentifier QuestionId { get; set; }

    public required AnswerOptionIdentifier OptionId { get; set; }

    public required CopyPosition Position { get; set; }

    public required OptionText Text { get; set; }

    public required Correctness IsCorrect { get; set; }
}

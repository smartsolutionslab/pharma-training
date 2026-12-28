using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;

/// <summary>A question of Assessment's local copy of a test definition, at its 1-based position in Editorial's order. For scoring only.</summary>
public sealed class TestQuestionCopy
{
    public required CourseVersionIdentifier CourseVersionId { get; set; }

    public required QuestionVersionIdentifier QuestionId { get; set; }

    public required CopyPosition Position { get; set; }

    public required ChapterIdentifier ChapterId { get; set; }

    public TestQuestionType Type { get; set; }

    public required QuestionText Text { get; set; }

    public List<TestOptionCopy> Options { get; set; } = [];
}

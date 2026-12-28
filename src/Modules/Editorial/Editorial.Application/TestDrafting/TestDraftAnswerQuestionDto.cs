namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.TestDrafting;

/// <summary>One drafted question as the model wrote it, naming its chapter by number: untrusted until checked.</summary>
public sealed record TestDraftAnswerQuestionDto(
    int Chapter,
    TestDraftAnswerType Type,
    string Text,
    IReadOnlyList<TestDraftAnswerOptionDto> Options);

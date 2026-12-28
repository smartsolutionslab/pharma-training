using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.TestDrafting;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ApplyAiTestDraft;

/// <summary>
/// One tracked load; the model is asked about that instance and its draft applied to it. Nothing is held while the
/// model answers: the version's row version refuses the save if the version changed meanwhile (ADR 0002), which costs
/// the model call. Exceptions from the model's client are not caught (ADR 0008 D8), and nothing is saved then.
/// </summary>
public sealed class ApplyAiTestDraftHandler(
    ICourseVersionStore versions,
    IEditorialUnitOfWork unitOfWork,
    IChatClient model)
    : ICommandHandler<ApplyAiTestDraft, Result<EditorialTestDraftDto>>
{
    public async Task<Result<EditorialTestDraftDto>> HandleAsync(
        ApplyAiTestDraft command,
        CancellationToken cancellationToken)
    {
        Ensure.That(command).IsNotNull();

        var applied = await versions.ChangeAsync(
            unitOfWork,
            command.Version,
            version => ApplyAsync(version, cancellationToken),
            cancellationToken);
        return applied switch
        {
            ApiError error => error,
            AppliedTestDraft draft => draft.ToDto(),
        };
    }

    private async Task<Result<AppliedTestDraft>> ApplyAsync(
        CourseVersion version,
        CancellationToken cancellationToken) =>
        await TestDrafter.DraftAsync(model, version, cancellationToken) switch
        {
            ApiError error => error,
            TestDraft draft => Apply(version, draft),
        };

    private static Result<AppliedTestDraft> Apply(
        CourseVersion version,
        TestDraft draft) =>
        version.ApplyAiTestDraft(draft.Questions, QuestionIdentifier.New, AnswerOptionIdentifier.New) switch
        {
            DomainError refusal => CourseVersionFailures.From(refusal),
            IReadOnlyList<QuestionIdentifier> questions => new AppliedTestDraft(
                questions,
                draft.LeftOutChapters,
                draft.TruncatedChapters),
        };
}

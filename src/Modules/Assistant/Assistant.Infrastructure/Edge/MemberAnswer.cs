namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A member of the pharmacy, without a name once erased (#115); the job function is not read.</summary>
internal sealed record MemberAnswer(
    Guid PersonId,
    string? Name);

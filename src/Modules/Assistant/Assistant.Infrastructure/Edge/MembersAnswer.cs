namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>A page of a pharmacy's active members from Compliance.</summary>
[HoldsPrimitives("Compliance's JSON for a page of a pharmacy's members; MembersAnswerMappings reads it.")]
internal sealed record MembersAnswer(
    IReadOnlyList<MemberAnswer> Items,
    int TotalCount,
    int Page,
    int PageSize) : IAnswer
{
    public bool IsWhole => Items.All(member => member is not null && member.PersonId != Guid.Empty);
}

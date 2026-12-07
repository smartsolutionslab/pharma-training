namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;

/// <summary>
/// A pharmacy's active members, read from Compliance's member list as the caller (#616 D20), only to resolve the names
/// a user gave: Compliance refuses a caller who may not assign courses in the pharmacy. Never a tool's answer: no member
/// list and no person id reaches the model.
/// </summary>
public interface IPharmacyMembers
{
    /// <summary>A page of the pharmacy's active members, as Compliance pages them.</summary>
    Task<Result<PagedResult<PharmacyMember>, ApiError>> ListMembersAsync(
        Guid pharmacy,
        Page page,
        PageSize pageSize,
        CancellationToken cancellationToken);
}

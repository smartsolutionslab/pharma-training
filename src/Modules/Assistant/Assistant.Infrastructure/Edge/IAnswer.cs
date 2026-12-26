namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

/// <summary>
/// An answer of an owning module. The serializer refuses a missing or null property, but not a null element of a
/// list, so each answer says whether it has none.
/// </summary>
internal interface IAnswer
{
    bool IsWhole { get; }
}

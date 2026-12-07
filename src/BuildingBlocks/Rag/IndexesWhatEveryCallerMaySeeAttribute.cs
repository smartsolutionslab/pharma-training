namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Rag;

/// <summary>
/// Declares that everything the class puts into its module's <see cref="ModuleVectorIndex{TContext}"/> may be seen by
/// every caller of the module's agents, today every signed-in user. A search returns any record of the module's
/// <c>embeddings</c> table to whoever asks, so a class that calls <c>IndexAsync</c> or <c>ReplaceAsync</c> carries this attribute and says why;
/// the architecture rule VectorIndexesHoldWhatEveryCallerMaySee fails one without it. Content some callers may not see
/// (a draft, a pharmacy's own records, a course only its assigned learners may open) cannot carry it truthfully: it
/// needs a filter on the search first, which is a decision of its own (docs/adr/0059).
/// </summary>
/// <remarks>
/// The reason is required: it says why every caller may read what the class indexes
/// (<c>[IndexesWhatEveryCallerMaySee("Only published chapters; every signed-in user may read a published course")]</c>).
/// VectorIndexesHoldWhatEveryCallerMaySee fails a blank one. The constructor does not guard it: it runs when reflection
/// reads the attribute, where a throw would crash the rule instead of naming the class.
/// </remarks>
/// <param name="reason">Why every caller of the module's agents may see what the class indexes.</param>
[AttributeUsage(AttributeTargets.Class)]
public sealed class IndexesWhatEveryCallerMaySeeAttribute(string reason) : Attribute
{
    /// <summary>Gets why every caller of the module's agents may see what the class indexes, as given.</summary>
    public string Reason { get; } = reason;
}

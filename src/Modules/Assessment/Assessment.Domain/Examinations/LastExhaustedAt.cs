namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

/// <summary>The instant the examination was last exhausted; an unlock keeps it.</summary>
public sealed record LastExhaustedAt(Timestamp Instant) : LastExhaustion;

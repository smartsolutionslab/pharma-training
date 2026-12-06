namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;

/// <summary>A value a tool's request holds, with a person in it that is not marked: the model would choose it.</summary>
public sealed record ProbeToolFilter(ProbePersonId Person);

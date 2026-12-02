namespace SmartSolutionsLab.PharmaTraining.DemoSeeder;

/// <summary>A published course version the seed found or made: its id, and the course it is a version of.</summary>
internal sealed record SeededVersion(
    string Id,
    string CourseId);

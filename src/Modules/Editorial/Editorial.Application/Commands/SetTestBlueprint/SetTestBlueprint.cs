using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetTestBlueprint;

/// <summary>
/// Gives a draft the test blueprint it is to be tested by: how many questions, the passing score and how long a
/// certificate is valid. A changed blueprint sends every question back to review, and under four eyes the editor
/// who changed it does not publish the version.
/// </summary>
public sealed record SetTestBlueprint(
    CourseVersionIdentifier Version,
    TestBlueprint Blueprint,
    PersonIdentifier Editor) : ICommand<Result<Unit>>;

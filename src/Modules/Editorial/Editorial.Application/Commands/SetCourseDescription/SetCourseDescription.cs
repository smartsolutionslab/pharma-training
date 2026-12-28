using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.SetCourseDescription;

/// <summary>Sets or replaces a draft's description (#503).</summary>
public sealed record SetCourseDescription(
    CourseVersionIdentifier Version,
    CourseDescription Description) : ICommand<Result<Unit>>;

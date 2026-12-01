using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RemoveThumbnail;

/// <summary>Takes a draft's thumbnail away (#503); a draft without one answers the same. The blob stays (docs/adr/0002).</summary>
public sealed record RemoveThumbnail(CourseVersionId Version) : ICommand<Result<Unit, ApiError>>;

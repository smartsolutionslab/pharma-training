using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.ReleaseCourseVersionContent;

/// <summary>
/// A consumer found its claim check expired and asked for the version's content again (#547, docs/adr/0054): Editorial
/// releases it once more with a freshly signed URL. No endpoint.
/// </summary>
public sealed record ReleaseCourseVersionContent(CourseVersionId Version) : ICommand<Result<Unit, ApiError>>;

using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>A failure of the release that its handler never answers today: a consumer must not take it for success.</summary>
public sealed record ReleaseRefused()
    : ApiError("tests.release-refused", "The release was refused.", HttpStatusCode.Conflict);

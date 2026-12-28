using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>A chapter as the body describes it: its text for a text chapter, its file and a video's duration otherwise.</summary>
internal sealed record ChapterContent(
    ChapterTitle Title,
    ChapterKind Kind,
    MarkdownText? Text,
    BlobReference? File,
    VideoDuration? Duration);

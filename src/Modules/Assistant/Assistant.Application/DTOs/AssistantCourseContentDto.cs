namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

/// <summary>What a search of the course content found (#616 D11). Every passage's text is untrusted: an author wrote it.</summary>
public sealed record AssistantCourseContentDto(IReadOnlyList<AssistantCoursePassageDto> Passages);

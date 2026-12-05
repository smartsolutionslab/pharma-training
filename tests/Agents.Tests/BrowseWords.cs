using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;

namespace SmartSolutionsLab.PharmaTraining.Agents.Tests;

/// <summary>A paged query whose page may be absent: the first page, then.</summary>
public sealed record BrowseWords(
    string Text,
    Page? Page,
    PageSize PageSize) : IQuery<Result<PagedResult<string>, ApiError>>;

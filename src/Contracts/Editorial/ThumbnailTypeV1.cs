using System.Text.Json.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

/// <summary>What image a course version's thumbnail is; travels by name, numbered from 1 so that a missing value is none of them.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ThumbnailTypeV1>))]
public enum ThumbnailTypeV1
{
    Png = 1,
    Jpeg = 2,
    Webp = 3,
}

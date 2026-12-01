using System.Text.Json.Serialization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// The image a thumbnail upload is for (#503): Png, Jpeg or Webp; travels by name. There is no 0, so a body that leaves
/// the type out has none rather than Png. Only the thumbnail uploads request uses it.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<EditorialThumbnailType>))]
public enum EditorialThumbnailType
{
    Png = 1,
    Jpeg = 2,
    Webp = 3,
}

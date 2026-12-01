namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

/// <summary>What image a course version's thumbnail is (#503, docs/adr/0051), numbered from 1 so that a missing value is none of them.</summary>
public enum ThumbnailType
{
    Png = 1,
    Jpeg = 2,
    Webp = 3,
}

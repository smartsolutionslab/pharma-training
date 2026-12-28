using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>The order the body names, as Editorial's chapter ids; what a refused one answers is the endpoint's to say.</summary>
internal static class ReorderEditorialChaptersRequestMappings
{
    extension(ReorderEditorialChaptersRequest request)
    {
        /// <summary>
        /// The chapters in the new order; none when the body names no list (the binder leaves a property the body lacks
        /// null, whatever the record says) or a chapter that is the empty Guid.
        /// </summary>
        public bool TryToOrder([NotNullWhen(true)] out IReadOnlyList<ChapterIdentifier>? order)
        {
            order = null;
            if (request.Chapters is not { } chapters) return false;

            List<ChapterIdentifier> found = [];
            foreach (var each in chapters)
            {
                if (!ChapterIdentifier.TryFrom(each, out var chapter)) return false;

                found.Add(chapter);
            }

            order = found;
            return true;
        }
    }
}

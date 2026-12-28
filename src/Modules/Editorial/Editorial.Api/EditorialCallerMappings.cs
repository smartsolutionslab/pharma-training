using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.CreateCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.Commands.RepublishCourseVersions;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api;

/// <summary>The caller as Editorial's own values. The token's subject is never the empty Guid, so the factory never refuses it.</summary>
public static class EditorialCallerMappings
{
    extension(EditorialCaller caller)
    {
        public PersonIdentifier ToPersonIdentifier()
        {
            Ensure.That(caller).IsNotNull();

            return PersonIdentifier.From(caller.Person);
        }

        /// <summary>
        /// The caller's display name, to record with an approval (#205) or a return (#220). A missing, blank or too long
        /// name, or one holding a character a reader cannot see or that turns the text around (see
        /// <see cref="ReviewerName"/>), is no name; there is no fallback to <c>preferred_username</c>.
        /// </summary>
        public bool TryToReviewerName([NotNullWhen(true)] out ReviewerName? name)
        {
            Ensure.That(caller).IsNotNull();

            return ReviewerName.TryFrom(caller.Name, out name);
        }

        /// <summary>A republish (ADR 0019) the caller runs, recorded in the caller's name.</summary>
        public RepublishCourseVersions ToRepublishCourseVersions() => new(caller.ToPersonIdentifier());

        /// <summary>A new course, whose first draft the caller starts.</summary>
        public CreateCourse ToCreateCourse(CourseTitle title) => new(title, caller.ToPersonIdentifier());
    }
}

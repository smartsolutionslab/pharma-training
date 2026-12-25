using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

/// <summary>
/// The ids a route or a body names, as Compliance's own. None of them may be the empty Guid, which the factory throws on; an
/// endpoint that answers it differently refuses it before.
/// </summary>
internal static class ComplianceIdMappings
{
    extension(Guid id)
    {
        public AssignmentId ToAssignmentId() => AssignmentId.From(id);

        public CourseId ToCourseId() => CourseId.From(id);

        public PersonId ToPersonId() => PersonId.From(id);

        public PharmacyId ToPharmacyId() => PharmacyId.From(id);
    }
}

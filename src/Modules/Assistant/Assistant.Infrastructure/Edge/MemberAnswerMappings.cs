using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Infrastructure.Edge;

internal static class MemberAnswerMappings
{
    extension(MemberAnswer member)
    {
        public PharmacyMember ToPharmacyMember() => new(
            PersonIdentifier.From(member.PersonId),
            member.Name is null ? null : LearnerName.From(member.Name));
    }
}

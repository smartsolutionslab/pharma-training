using System.Linq.Expressions;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.DTOs;

public static class PharmacyMappings
{
    /// <summary>
    /// For an EF Core <c>Select</c> of pharmacies where exactly one membership is <paramref name="mine"/>. Whose a
    /// membership is lies in its private storage, so Infrastructure passes how to tell.
    /// </summary>
    public static Expression<Func<Pharmacy, MyPharmacyDto>> ToMyPharmacyDtoExpression(
        Expression<Func<Membership, bool>> mine) =>
        pharmacy => pharmacy.Memberships
            .Where(mine.Compile())
            .Select(membership => new MyPharmacyDto(
                pharmacy.Id.Value,
                pharmacy.Name.Value,
                membership.Id.Value,
                membership.Role.ToDto(),
                membership.JobFunction.ToDto(),
                membership.Role.Grants(Capability.ManageMembers),
                membership.Role.Grants(Capability.AssignCourses)))
            .Single();

    extension(Pharmacy pharmacy)
    {
        /// <summary>The pharmacy as the member of <paramref name="membership"/> sees it.</summary>
        public MyPharmacyDto ToMyPharmacyDto(Membership membership)
        {
            Ensure.That(pharmacy).IsNotNull();
            Ensure.That(membership).IsNotNull();

            return new MyPharmacyDto(
                pharmacy.Id.Value,
                pharmacy.Name.Value,
                membership.Id.Value,
                membership.Role.ToDto(),
                membership.JobFunction.ToDto(),
                membership.Role.Grants(Capability.ManageMembers),
                membership.Role.Grants(Capability.AssignCourses));
        }
    }
}

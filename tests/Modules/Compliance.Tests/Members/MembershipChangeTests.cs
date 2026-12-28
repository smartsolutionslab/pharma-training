using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Members;

public class MembershipChangeTests
{
    [Fact]
    public void A_change_at_version_one_is_refused() =>
        Should.Throw<GuardException>(() => MembershipChange.Of(
            MembershipIdentifier.From(Guid.CreateVersion7()),
            PersonIdentifier.From(Guid.CreateVersion7()),
            PharmacyIdentifier.From(Guid.CreateVersion7()),
            MembershipVersion.First,
            MemberName.From("Ada Lovelace"),
            JobFunction.Pta,
            MembershipRole.Manager));
}

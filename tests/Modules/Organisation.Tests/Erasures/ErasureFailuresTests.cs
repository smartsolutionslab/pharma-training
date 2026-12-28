using System.Net;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

public class ErasureFailuresTests
{
    [Fact]
    public void Each_erasure_failure_has_its_code_and_status()
    {
        var lastManager = ErasureFailures.LastManager();
        lastManager.Code.ShouldBe("organisation.erasure-refused-last-manager");
        lastManager.Status.ShouldBe(HttpStatusCode.Conflict);
        lastManager.Message.ShouldBe("The person is the last active manager of a pharmacy. Make another member manager there first.");

        var notFound = ErasureFailures.NotFound(ErasureIdentifier.New());
        notFound.Code.ShouldBe("organisation.erasure-not-found");
        notFound.Status.ShouldBe(HttpStatusCode.NotFound);
        notFound.Message.ShouldBe("This erasure does not exist.");

        var pending = ErasureFailures.Pending();
        pending.Code.ShouldBe("organisation.erasure-pending");
        pending.Status.ShouldBe(HttpStatusCode.Conflict);
        pending.Message.ShouldBe("The data of the person with this address or account is being erased. No invitation or membership can be started for them until the erasure is complete.");
    }

    [Fact]
    public void A_lost_race_of_either_kind_is_a_concurrent_save_that_names_no_pharmacy()
    {
        LostRace[] races = [new VersionMovedOn(), new SaveDeadlocked("40P01")];

        foreach (var race in races)
        {
            var error = ErasureFailures.LostRace(race);

            error.Code.ShouldBe("organisation.concurrent-save");
            error.Status.ShouldBe(HttpStatusCode.Conflict);
        }
    }
}

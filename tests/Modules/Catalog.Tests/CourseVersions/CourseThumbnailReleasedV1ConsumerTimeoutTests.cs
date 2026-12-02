using JasperFx;
using JasperFx.CodeGeneration;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Application.Consumers;
using Wolverine;
using Wolverine.Runtime.Handlers;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Tests.CourseVersions;

/// <summary>
/// #509: Wolverine cancels a handler after its execution timeout, 60 seconds unless the chain has its own. The released
/// thumbnail is copied in one request that may take up to the copy's network timeout, started while the 15-minute
/// source URL is valid, so the consumer needs at least the URL's lifetime plus one network timeout (docs/adr/0002).
/// </summary>
public class CourseThumbnailReleasedV1ConsumerTimeoutTests
{
    [Fact]
    public void Its_chain_is_given_thirty_minutes_instead_of_wolverines_default()
    {
        var chain = HandlerChain.For<CourseThumbnailReleasedV1Consumer>(
            nameof(CourseThumbnailReleasedV1Consumer.HandleAsync),
            new HandlerGraph());

        new ConsumerTimeoutPolicy().Apply([chain], new GenerationRules(), Substitute.For<IServiceContainer>());

        var timeout = TimeSpan.FromSeconds(chain.ExecutionTimeoutInSeconds ?? new WolverineOptions().DefaultExecutionTimeout.TotalSeconds);
        timeout.ShouldBe(TimeSpan.FromMinutes(30));
        timeout.ShouldBeGreaterThanOrEqualTo(BlobUrlLifetime.Maximum + AzureBlobCopies.NetworkTimeout);
    }
}

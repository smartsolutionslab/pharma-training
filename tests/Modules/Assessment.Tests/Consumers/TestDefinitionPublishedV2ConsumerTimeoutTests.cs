using JasperFx;
using JasperFx.CodeGeneration;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.Consumers;
using Wolverine;
using Wolverine.Runtime.Handlers;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Consumers;

/// <summary>
/// #547: Wolverine cancels a handler after its execution timeout, 60 seconds unless the chain has its own. Reading a claim
/// check may copy the released document in one request and then read the copy in another, each of which may take up to the
/// copy's network timeout, so the consumer gets thirty minutes like the file and thumbnail consumers (docs/adr/0054).
/// </summary>
public class TestDefinitionPublishedV2ConsumerTimeoutTests
{
    [Fact]
    public void Its_chain_is_given_thirty_minutes_instead_of_wolverines_default()
    {
        var chain = HandlerChain.For<TestDefinitionPublishedV2Consumer>(
            nameof(TestDefinitionPublishedV2Consumer.HandleAsync),
            new HandlerGraph());

        new ConsumerTimeoutPolicy().Apply([chain], new GenerationRules(), Substitute.For<IServiceContainer>());

        var timeout = TimeSpan.FromSeconds(chain.ExecutionTimeoutInSeconds ?? new WolverineOptions().DefaultExecutionTimeout.TotalSeconds);
        timeout.ShouldBe(TimeSpan.FromMinutes(30));
        timeout.ShouldBeGreaterThanOrEqualTo(AzureBlobCopies.NetworkTimeout * 2);
    }
}

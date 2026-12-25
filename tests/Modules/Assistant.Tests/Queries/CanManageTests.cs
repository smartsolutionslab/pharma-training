using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.CanManage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

public class CanManageTests
{
    [Fact]
    public async Task The_answer_names_the_permission_the_endpoints_policy_granted()
    {
        var handler = new CanManageHandler();

        var result = await handler.HandleAsync(new CanManage(), TestContext.Current.CancellationToken);

        result.Value.ShouldBeOfType<PermissionDto>().Name.ShouldBe(AssistantPolicyNames.Manage);
    }
}

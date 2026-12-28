using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

/// <summary>
/// An editor sets the test blueprint of a draft and is recorded as the one who changed it. The version binds from the
/// route, so an empty or malformed id answers 400 before the body is checked. What the caller got wrong is refused
/// before it becomes a value object, whose factory would throw on it.
/// </summary>
public sealed class BlueprintEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPut(
            "/course-versions/{id:guid}/blueprint",
            async (CourseVersionIdentifier id, EditorialBlueprintRequest request, EditorialCaller caller, IDispatcher dispatcher, CancellationToken cancellationToken) =>
                Blueprint(request) switch
                {
                    ApiError error => error.ToProblem(),
                    TestBlueprint blueprint => (await dispatcher.SendAsync(
                        id.ToSetTestBlueprint(blueprint, caller),
                        cancellationToken)).ToHttpResult(),
                }).RequireAuthorization(EditorialPolicyNames.Edit);
    }

    /// <summary>The blueprint the caller sent, as values, or the first of its values out of range or missing, or what the blueprint refuses.</summary>
    private static Result<TestBlueprint> Blueprint(EditorialBlueprintRequest request)
    {
        if (!request.TryToQuestionCount(out var count)) return CourseVersionFailures.InvalidQuestionCount();

        if (!request.TryToScorePercent(out var score)) return CourseVersionFailures.InvalidPassingScore();

        if (!request.TryToRecurrenceInterval(out var validity)) return CourseVersionFailures.InvalidValidity();

        // The domain decides how few questions a test may have.
        return TestBlueprint.TryCreate(count, score, validity).WithApiErrors();
    }
}

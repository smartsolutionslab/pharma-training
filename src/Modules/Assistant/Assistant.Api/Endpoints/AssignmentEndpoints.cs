using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Api;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Api.Endpoints;

/// <summary>
/// Assigns a course to members of a pharmacy by their names (#616 D20): the endpoint that sends the assistant's confirmed
/// command <c>assign_course</c>, so the tool requires of its caller what this endpoint requires, a signed-in user, and
/// takes the learners from its body, as a chosen person must. Whether the caller may assign courses in the pharmacy is
/// Compliance's to decide, on the calls made as the caller (docs/adr/0003). Nothing is created in the assistant, so it
/// answers 200 with each learner assigned or refused; a body without a field is refused as
/// <c>assistant.invalid-assignment</c>. The web app does not call it: the panel confirms the tool's call instead.
/// </summary>
public sealed class AssignmentEndpoints : IEndpoint
{
    public void Map(IEndpointRouteBuilder endpoints)
    {
        Ensure.That(endpoints).IsNotNull();

        endpoints.MapPost("/pharmacies/{pharmacyId:guid}/assignments", AssignAsync)
            .RequireAuthorization()
            .Sends<AssignCourse>();
    }

    private static async Task<Results<Ok<AssistantCourseAssignmentDto>, ProblemHttpResult>> AssignAsync(
        Guid pharmacyId,
        AssistantAssignCourseRequest request,
        IDispatcher dispatcher,
        CancellationToken cancellationToken)
    {
        if (request is not { CourseTitle: { } courseTitle, Learners: { } learners, DueDate: { } dueDate })
        {
            return Result<AssistantCourseAssignmentDto, ApiError>.Failure(AssistantFailures.InvalidAssignment())
                .ToHttpResult();
        }

        var command = new AssignCourse(pharmacyId, courseTitle, learners, dueDate, request.RecurrenceMonths);
        return (await dispatcher.SendAsync(command, cancellationToken)).ToHttpResult();
    }
}

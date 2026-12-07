using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes.ChosenPersons;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// The rule's core reads endpoints and their API descriptions; these tests map probe endpoints on a small app over a
/// test server instead of starting the service hosts, and pass the core what that app describes.
/// </summary>
public class ChosenPersonsComeFromTheRequestTests
{
    private const string Reason = "checks the caller may ask about the learner";

    [Fact]
    public async Task The_probe_app_describes_its_endpoints()
    {
        var (endpoints, descriptions) = await MappedProbesAsync();

        endpoints.Count.ShouldBeGreaterThan(0);
        descriptions.Count.ShouldBeGreaterThan(0);
        descriptions.ShouldContain(description => description.RelativePath == "probe/learners/{learner}");
        descriptions.ShouldContain(description => description.RelativePath == "probe/assignments");
    }

    [Fact]
    public async Task A_chosen_person_taken_from_the_route_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenFromTheRoute),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chosen_person_taken_from_the_query_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenFromTheQuery),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chosen_person_taken_from_the_body_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenFromTheBody),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chosen_person_only_the_token_can_fill_fails_the_rule_and_asks_for_an_acting_person()
    {
        var violations = await ViolationsAsync();

        var violation = violations
            .Where(candidate => candidate.Contains(
                nameof(ProbeChosenFromTheToken),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        violation.ShouldContain("GET /probe/me/assignments");
        violation.ShouldContain($"sends {nameof(ProbeChosenFromTheToken)}");
        violation.ShouldContain("takes no Learner from its route, query or body");
        violation.ShouldContain("mark it [ActingPerson]");
        violation.ShouldContain($"[ChosenPerson(\"{nameof(ProbeChosenFromTheTokenHandler)} {Reason}\")]");
    }

    [Fact]
    public async Task A_chosen_person_sent_by_an_endpoint_left_out_of_the_document_fails_the_rule()
    {
        var violations = await ViolationsAsync();

        var violation = violations
            .Where(candidate => candidate.Contains(
                nameof(ProbeChosenLeftOutOfTheDocument),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        violation.ShouldContain("GET /probe/learners/{learner}/hidden");
        violation.ShouldContain("is left out of the OpenAPI document");
        violation.ShouldContain($"[ChosenPerson(\"{nameof(ProbeChosenLeftOutOfTheDocumentHandler)} {Reason}\")]");
    }

    [Fact]
    public async Task A_chosen_person_read_from_a_header_fails_the_rule()
    {
        var violations = await ViolationsAsync();

        var violation = violations
            .Where(candidate => candidate.Contains(
                nameof(ProbeChosenFromAHeader),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        violation.ShouldContain("GET /probe/headers");
        violation.ShouldContain("takes no Learner from its route, query or body");
        violation.ShouldContain($"[ChosenPerson(\"{nameof(ProbeChosenFromAHeaderHandler)} {Reason}\")]");
    }

    [Fact]
    public async Task A_chosen_person_in_a_nested_record_taken_from_the_route_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenInANestedRecordFromTheRoute),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chosen_person_in_a_nested_record_taken_from_a_record_nested_in_the_body_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenInANestedRecordFromTheBody),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chosen_person_in_a_nested_record_only_the_token_can_fill_fails_the_rule_naming_its_path()
    {
        var violations = await ViolationsAsync();

        var violation = violations
            .Where(candidate => candidate.Contains(
                nameof(ProbeChosenInANestedRecordFromTheToken),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        violation.ShouldContain("GET /probe/me/nested-assignments");
        violation.ShouldContain($"sends {nameof(ProbeChosenInANestedRecordFromTheToken)}");
        violation.ShouldContain("Assignment.Learner");
        violation.ShouldContain("takes no Learner from its route, query or body");
        violation.ShouldContain($"[ChosenPerson(\"{nameof(ProbeChosenInANestedRecordFromTheTokenHandler)} {Reason}\")]");
    }

    [Fact]
    public async Task A_chosen_person_taken_from_a_route_value_named_with_an_upper_case_id_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenFromAnUpperCaseId),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chosen_person_in_a_nested_record_taken_from_a_flat_body_passes_the_rule()
    {
        var violations = await ViolationsAsync();

        violations.ShouldNotContain(violation => violation.Contains(
            nameof(ProbeChosenInANestedRecordFromAFlatBody),
            StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_learner_elsewhere_in_the_body_does_not_fill_a_chosen_person_in_a_nested_record()
    {
        var violations = await ViolationsAsync();

        var violation = violations
            .Where(candidate => candidate.Contains(
                nameof(ProbeChosenInANestedRecordBesideAnUnrelatedLearner),
                StringComparison.Ordinal))
            .ShouldHaveSingleItem();
        violation.ShouldContain("POST /probe/mentorships");
        violation.ShouldContain("Assignment.Learner");
        violation.ShouldContain("takes no Learner from its route, query or body");
    }

    [Fact]
    public void The_rule_starts_no_host_without_a_chosen_person()
    {
        var model = ArchitectureModel.Of([typeof(SearchCourseContent).Assembly], []);

        var violations = new ChosenPersonsComeFromTheRequest().Violations(model);

        violations.ShouldBeEmpty();
    }

    private static async Task<List<string>> ViolationsAsync()
    {
        var (endpoints, descriptions) = await MappedProbesAsync();

        return [.. ChosenPersonsComeFromTheRequest.Violations(
            endpoints,
            descriptions)];
    }

    /// <summary>The endpoints a probe app maps, each sending a probe request, and the API descriptions it gives them.</summary>
    private static async Task<(IReadOnlyList<Endpoint> Endpoints, IReadOnlyList<ApiDescription> Descriptions)> MappedProbesAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddEndpointsApiExplorer();
        builder.Services.AddAuthorization();
        await using var app = builder.Build();

        app.MapGet("/probe/learners/{learner}", (Guid learner) => learner)
            .RequireAuthorization()
            .Sends<ProbeChosenFromTheRoute>();
        app.MapGet("/probe/assignments", (Guid learnerId) => learnerId)
            .RequireAuthorization()
            .Sends<ProbeChosenFromTheQuery>();
        app.MapPost("/probe/assignments", (ProbeAssignmentBody body) => body.Learner)
            .RequireAuthorization()
            .Sends<ProbeChosenFromTheBody>();
        app.MapGet("/probe/me/assignments", (ClaimsPrincipal user) => user.Identity?.Name)
            .RequireAuthorization()
            .Sends<ProbeChosenFromTheToken>();
        app.MapGet("/probe/learners/{learner}/hidden", (Guid learner) => learner)
            .RequireAuthorization()
            .ExcludeFromDescription()
            .Sends<ProbeChosenLeftOutOfTheDocument>();
        app.MapGet("/probe/headers", ([FromHeader] Guid learner) => learner)
            .RequireAuthorization()
            .Sends<ProbeChosenFromAHeader>();
        app.MapGet("/probe/learners/{learner}/assignments", (Guid learner) => learner)
            .RequireAuthorization()
            .Sends<ProbeChosenInANestedRecordFromTheRoute>();
        app.MapPost("/probe/nested-assignments", (ProbeNestedAssignmentBody body) => body.Assignment.Learner)
            .RequireAuthorization()
            .Sends<ProbeChosenInANestedRecordFromTheBody>();
        app.MapGet("/probe/me/nested-assignments", (ClaimsPrincipal user) => user.Identity?.Name)
            .RequireAuthorization()
            .Sends<ProbeChosenInANestedRecordFromTheToken>();
        app.MapGet("/probe/upper-case/{learnerID}", (Guid learnerID) => learnerID)
            .RequireAuthorization()
            .Sends<ProbeChosenFromAnUpperCaseId>();
        app.MapPost("/probe/flat-assignments", (ProbeAssignmentBody body) => body.Learner)
            .RequireAuthorization()
            .Sends<ProbeChosenInANestedRecordFromAFlatBody>();
        app.MapPost("/probe/mentorships", (ProbeUnrelatedLearnerBody body) => body.Mentorship.Learner)
            .RequireAuthorization()
            .Sends<ProbeChosenInANestedRecordBesideAnUnrelatedLearner>();

        await app.StartAsync(TestContext.Current.CancellationToken);
        IReadOnlyList<Endpoint> endpoints = [.. app.Services.GetRequiredService<EndpointDataSource>().Endpoints];
        IReadOnlyList<ApiDescription> descriptions = [.. app.Services
            .GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
            .SelectMany(group => group.Items)];
        await app.StopAsync(TestContext.Current.CancellationToken);
        return (endpoints, descriptions);
    }
}

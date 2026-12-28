using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListMyOpenCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.ListTeamOverdueCourses;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Queries.SearchCourseContent;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// What the model sees of the assistant's query tools, each one's name and input schema, whatever types the query holds.
/// A change here changes what the model is told, so it is a decision, not a refactoring.
/// </summary>
public sealed class QueryToolSchemaTests
{
    private const string Search =
        """
        {
          "type": "object",
          "properties": { "question": { "type": "string" } },
          "required": ["question"]
        }
        """;

    private const string PharmacyPage =
        """
        {
          "type": "object",
          "properties": {
            "pharmacy": { "type": "string", "format": "uuid" },
            "page": { "type": "integer", "minimum": 1, "maximum": 21474837 },
            "pageSize": { "type": "integer", "minimum": 1, "maximum": 100 }
          },
          "required": ["pharmacy", "page", "pageSize"]
        }
        """;

    private const string CoursePage =
        """
        {
          "type": "object",
          "properties": {
            "page": { "type": "integer", "minimum": 1, "maximum": 21474837 },
            "pageSize": { "type": "integer", "minimum": 1, "maximum": 100 }
          },
          "required": ["page", "pageSize"]
        }
        """;

    private readonly IDispatcher dispatcher = Substitute.For<IDispatcher>();

    [Fact]
    public void The_model_sees_search_course_content_with_a_question() =>
        ShouldBeSeenAs(
            DispatcherTool.For<SearchCourseContent>(dispatcher, "Searches."),
            "search_course_content",
            Search);

    [Fact]
    public void The_model_sees_list_my_open_courses_with_a_pharmacy_and_a_page() =>
        ShouldBeSeenAs(
            DispatcherTool.For<ListMyOpenCourses>(dispatcher, "Lists."),
            "list_my_open_courses",
            PharmacyPage);

    [Fact]
    public void The_model_sees_list_team_overdue_courses_with_a_pharmacy_and_a_page() =>
        ShouldBeSeenAs(
            DispatcherTool.For<ListTeamOverdueCourses>(dispatcher, "Lists."),
            "list_team_overdue_courses",
            PharmacyPage);

    [Fact]
    public void The_model_sees_list_courses_with_a_page() =>
        ShouldBeSeenAs(DispatcherTool.For<ListCourses>(dispatcher, "Lists."), "list_courses", CoursePage);

    private static void ShouldBeSeenAs(
        AIFunction tool,
        string name,
        string expected)
    {
        tool.Name.ShouldBe(name);
        var schema = JsonNode.Parse(tool.JsonSchema.GetRawText());
        JsonNode.DeepEquals(schema, JsonNode.Parse(expected)).ShouldBeTrue(JsonSerializer.Serialize(schema));
    }
}

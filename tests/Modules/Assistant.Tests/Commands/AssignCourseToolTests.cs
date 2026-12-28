using System.Text.Json;
using System.Text.Json.Nodes;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Commands;

/// <summary>
/// #730: what the model sees of <c>assign_course</c>, its name and its input schema, whatever types the command holds. A
/// change here changes what the model is told, so it is a decision, not a refactoring.
/// </summary>
public sealed class AssignCourseToolTests
{
    private const string Schema =
        """
        {
          "type": "object",
          "properties": {
            "pharmacy": { "type": "string", "format": "uuid" },
            "courseTitle": { "type": "string" },
            "learners": { "type": "array", "items": { "type": "string" } },
            "dueDate": { "type": "string", "format": "date" },
            "recurrenceMonths": { "type": ["integer", "null"] }
          },
          "required": ["pharmacy", "courseTitle", "learners", "dueDate", "recurrenceMonths"],
          "additionalProperties": false
        }
        """;

    [Fact]
    public void The_model_sees_assign_course_with_plain_values_as_its_arguments()
    {
        var tool = DispatcherTool.ForConfirmedCommand<AssignCourse>(Substitute.For<IDispatcher>(), "Assigns a course.");

        tool.Name.ShouldBe("assign_course");
        var schema = JsonNode.Parse(tool.JsonSchema.GetRawText());
        JsonNode.DeepEquals(schema, JsonNode.Parse(Schema)).ShouldBeTrue(JsonSerializer.Serialize(schema));
    }
}

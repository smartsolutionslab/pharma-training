using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

public class ValueObjectJsonSchemaTests
{
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new ValueObjectJsonConverterFactory() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    private static readonly JsonElement Text =
        JsonSerializer.Deserialize<JsonElement>("{\"$schema\":\"a dialect\",\"type\":\"string\"}");

    [Fact]
    public void A_value_object_is_described_as_its_backing_value_with_the_members_description()
    {
        var member = new JsonObject { ["description"] = "Its name." };
        var described = Describe(typeof(Title), member, nullable: false);

        described.ShouldBe("{\"type\":\"string\",\"description\":\"Its name.\"}");
    }

    [Fact]
    public void One_a_member_may_leave_null_says_so() =>
        Describe(typeof(Title), true, nullable: true).ShouldBe("{\"type\":[\"string\",\"null\"]}");

    [Fact]
    public void A_collections_elements_are_described_too()
    {
        var list = new JsonObject { ["type"] = "array" };
        var dictionary = new JsonObject { ["type"] = "object" };
        var described = Describe(typeof(IReadOnlyList<Title>), list, nullable: false);
        var valuesDescribed = Describe(typeof(Dictionary<string, Title>), dictionary, nullable: false);

        described.ShouldBe("{\"type\":\"array\",\"items\":{\"type\":\"string\"}}");
        valuesDescribed.ShouldBe("{\"type\":\"object\",\"additionalProperties\":{\"type\":\"string\"}}");
    }

    [Fact]
    public void Any_other_types_schema_stays_as_it_is()
    {
        var number = new JsonObject { ["type"] = "integer" };

        Describe(typeof(int), number, nullable: true).ShouldBe("{\"type\":\"integer\"}");
    }

    private static string Describe(
        Type type,
        JsonNode node,
        bool nullable) =>
        ValueObjectJsonSchema.Describe(
            Json.GetTypeInfo(type),
            nullable,
            node,
            _ => Text).ToJsonString();
}

using System.Text.Json;

namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

public class ValueObjectJsonConverterTests
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new ValueObjectJsonConverterFactory() } };

    [Fact]
    public void A_value_object_is_its_backing_value_in_json()
    {
        var title = Title.From("Ada");

        JsonSerializer.Serialize(title, Json).ShouldBe("\"Ada\"");
        JsonSerializer.Deserialize<Title>("\"Ada\"", Json).ShouldBe(title);
    }

    [Fact]
    public void A_dictionarys_key_is_its_backing_value_too()
    {
        var json = JsonSerializer.Serialize(new Dictionary<Title, int> { [Title.From("Ada")] = 1 }, Json);

        json.ShouldBe("{\"Ada\":1}");
        JsonSerializer.Deserialize<Dictionary<Title, int>>(json, Json)!.Keys.Single().ShouldBe(Title.From("Ada"));
    }

    [Fact]
    public void A_value_the_factory_refuses_fails_with_the_factorys_error() =>
        Should.Throw<GuardException>(() => JsonSerializer.Deserialize<Title>(
                    "\" \"",
                    Json));

    [Fact]
    public void Only_a_value_object_over_one_value_has_a_backing_value()
    {
        var backing = ValueObjectJsonConverterFactory.BackingValue(typeof(Title))?.Name;

        backing.ShouldBe("String");
        ValueObjectJsonConverterFactory.BackingValue(typeof(string)).ShouldBeNull();
        ValueObjectJsonConverterFactory.BackingValue(typeof(IValueObject<string>)).ShouldBeNull();
    }

    [Fact]
    public void A_value_object_without_a_factory_is_an_error_that_does_not_pass_silently() =>
        Should.Throw<Exception>(() => JsonSerializer.Deserialize<Factoryless>(
                    "1",
                    Json));
}

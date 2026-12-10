using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.ModelCalls;

/// <summary>
/// Reads a model's answer, untrusted input, into the JSON shape its call asked for, strictly: web names, nullable
/// annotations and required constructor parameters respected, numbers only as numbers, and the call's kinds read by the
/// converter it gives. What cannot be read whole is no answer; each call reports that with its own error.
/// </summary>
public static class ModelAnswers
{
    /// <summary>The strict options of an answer whose kinds <paramref name="kinds"/> reads.</summary>
    public static JsonSerializerOptions StrictOptions(JsonConverter kinds) => new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        NumberHandling = JsonNumberHandling.Strict,
        Converters = { kinds },
    };

    /// <summary>
    /// The answer, or none when the text is blank, is no JSON of the shape, or reads as null or as an answer that
    /// <paramref name="isWhole"/> refuses: the serializer refuses a null property, but not a null element of a list, which
    /// the caller checks there. Any other exception the serializer throws is left to the caller.
    /// </summary>
    public static Option<TAnswer> Read<TAnswer>(
        string text,
        JsonSerializerOptions options,
        Func<TAnswer, bool> isWhole)
        where TAnswer : class
    {
        Ensure.That(options).IsNotNull();
        Ensure.That(isWhole).IsNotNull();

        if (string.IsNullOrWhiteSpace(text)) return Option<TAnswer>.None;

        TAnswer? answer;
        try
        {
            answer = JsonSerializer.Deserialize<TAnswer>(text, options);
        }
        catch (JsonException)
        {
            return Option<TAnswer>.None;
        }

        if (answer is null || !isWhole(answer)) return Option<TAnswer>.None;

        return Option<TAnswer>.Some(answer);
    }
}

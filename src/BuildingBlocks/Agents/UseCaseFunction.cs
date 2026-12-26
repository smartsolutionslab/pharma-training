using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

/// <summary>
/// A command or query as a function the model may call. The arguments are the model's output, untrusted input: they
/// become the request record or the model is told they do not fit, and the handler validates them as it would a request
/// body. The function holds no logic of its own.
/// </summary>
internal sealed class UseCaseFunction : AIFunction
{
    /// <summary>
    /// Web defaults, but a missing argument or a null where the record allows none is refused, not defaulted; a
    /// <see cref="Page"/> and a <see cref="PageSize"/> are whole numbers within their bounds; an absent
    /// <see cref="Option{T}"/> is <c>null</c>, in the arguments and in the answer.
    /// </summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        Converters = { new PageJsonConverter(), new PageSizeJsonConverter(), new OptionJsonConverterFactory() },
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { OptionsAreRequired, ActingPersonsFromTheirGuid } },
    };

    /// <summary>The same options for the schema, which describe an <see cref="Option{T}"/> property as its value's type.</summary>
    private static readonly JsonSerializerOptions SchemaJson = new(Json)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { OptionsAreRequired, OptionsAsTheirValues, ActingPersonsLeftOut } },
    };

    private readonly Type request;
    private readonly Type result;
    private readonly bool readsOnly;
    private readonly IDispatcher dispatcher;

    /// <summary>
    /// Whether a call is sent only once the host confirmed it (<see cref="DispatcherTool.ForConfirmedCommand"/>): inside
    /// an approved invocation, for the call id, name and arguments the host recorded in <see cref="ConfirmedToolCalls"/>.
    /// </summary>
    private readonly bool confirmed;

    /// <summary>The JSON names of the request's acting persons (<see cref="ActingPersonAttribute"/>), which the caller fills.</summary>
    private readonly IReadOnlyList<string> actingPersons;

    /// <summary>The argument names the schema gives the model, exactly as it names them: the request's own, less its acting persons.</summary>
    private readonly HashSet<string> keys;

    public UseCaseFunction(
        Type request,
        IDispatcher dispatcher,
        string description,
        bool confirmed = false)
    {
        var problems = confirmed ? DispatcherTool.ConfirmedCommandProblems(request) : DispatcherTool.Problems(request);
        if (problems.Count > 0) throw new InvalidOperationException(string.Join(" ", problems));

        var contracts = DispatcherTool.Contracts(request);

        this.request = request;
        this.dispatcher = dispatcher;
        this.confirmed = confirmed;
        result = contracts[0].GetGenericArguments()[0];
        readsOnly = contracts[0].GetGenericTypeDefinition() == typeof(IQuery<>);
        actingPersons = [.. Json.GetTypeInfo(request).Properties.Where(IsActingPerson).Select(property => property.Name)];
        Name = SnakeCase(request.Name);
        Description = description;
        JsonSchema = Schema(
            request,
            confirmed);
        keys = JsonSchema.TryGetProperty("properties", out var properties)
            ? properties.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal)
            : [];
    }

    public override string Name { get; }

    public override string Description { get; }

    public override JsonElement JsonSchema { get; }

    public override JsonSerializerOptions JsonSerializerOptions => Json;

    protected override async ValueTask<object?> InvokeCoreAsync(
        AIFunctionArguments arguments,
        CancellationToken cancellationToken)
    {
        Ensure.That(arguments).IsNotNull();

        if (confirmed && !IsConfirmedCall())
        {
            return $"Refused: {request.Name} changes state and runs only after the user confirmed this exact call in the agent panel; nothing was sent.";
        }

        // What the panel showed must be what binds: binding ignores a key the request does not have and reads keys in
        // any case, so the user could have confirmed a value that is never sent, or one of two that differ only in case.
        if (confirmed && Unbound(arguments.Keys) is { Count: > 0 } unbound)
        {
            var named = string.Join(", ", keys.Order(StringComparer.Ordinal));
            var held = string.Join(", ", unbound);
            return $"Refused: {request.Name} takes each of its arguments ({named}) once and under its exact name, and this "
                + $"call's {held} would not bind as the user confirmed them; nothing was sent.";
        }

        var values = new Dictionary<string, object?>(arguments);
        if (actingPersons.Count > 0)
        {
            var subject = ToolAccess.Subject();
            if (!subject.HasValue)
            {
                return $"Refused: {request.Name} acts for the signed-in caller, and this call has no caller whose access token names a person, so it is not sent.";
            }

            // The acting person is the caller, whatever the model sent under that name, in whatever case.
            foreach (var key in values.Keys.Where(key => actingPersons.Contains(
                key,
                StringComparer.OrdinalIgnoreCase)).ToList())
            {
                values.Remove(key);
            }

            foreach (var name in actingPersons)
            {
                values[name] = subject.Value;
            }
        }

        object? message;
        try
        {
            message = JsonSerializer.SerializeToElement(
                values,
                Json).Deserialize(
                request,
                Json);
        }
        catch (JsonException exception)
        {
            return Refused(exception);
        }
        catch (NotSupportedException exception)
        {
            // The record, or a type in it, has no constructor JSON can call: no arguments can build it.
            return Refused(exception);
        }
        catch (ArgumentException exception)
        {
            // A constructor of the record, or of a value in it, refused what the model gave.
            return Refused(exception);
        }

        if (message is null) return $"The arguments are not a {request.Name}.";

        if (await ToolAccess.RefusalAsync(request) is { } refusal) return $"Refused: {refusal}";

        var dispatch = typeof(IDispatcher).GetMethod(readsOnly ? nameof(IDispatcher.QueryAsync) : nameof(IDispatcher.SendAsync))
            ?? throw new InvalidOperationException("The dispatcher has no method to send the request with.");
        var handled = dispatch.MakeGenericMethod(result).Invoke(dispatcher, [message, cancellationToken]) as Task
            ?? throw new InvalidOperationException("The dispatcher returned no task.");
        await handled;
        return Answer(Read(handled, nameof(Task<object>.Result)));
    }

    /// <summary>
    /// Whether this invocation is an approved call the host confirmed in this HTTP request, with this tool's name and the
    /// arguments the call holds, and its confirmation was not used yet; using it here uses it up.
    /// </summary>
    private bool IsConfirmedCall() =>
        FunctionInvokingChatClient.CurrentContext?.CallContent is { } call
        && ConfirmedToolCalls.TryConsume(
            call.CallId,
            Name,
            call.Arguments ?? new Dictionary<string, object?>());

    /// <summary>
    /// The keys of a call that do not bind as written, in the call's order: each that is not exactly one of the request's
    /// argument names, and each of two or more that differ only in case.
    /// </summary>
    private List<string> Unbound(ICollection<string> called)
    {
        var byCase = called.GroupBy(key => key, StringComparer.OrdinalIgnoreCase).ToDictionary(
            group => group.Key,
            group => group.Count(),
            StringComparer.OrdinalIgnoreCase);
        return [.. called.Where(key => !keys.Contains(key) || byCase[key] > 1)];
    }

    /// <summary>A property's value, read by reflection; a property that is missing or holds null is a bug in this class.</summary>
    private static object Read(
        object from,
        string property) =>
        from.GetType().GetProperty(property)?.GetValue(from)
            ?? throw new InvalidOperationException($"{from.GetType()} has no {property} to read.");

    /// <summary>The arguments did not become the request: the model is told why, and the request is not sent.</summary>
    private string Refused(Exception exception) => $"The arguments are not a {request.Name}: {exception.Message}";

    /// <summary>
    /// A <see cref="Page"/> or a <see cref="PageSize"/> as the whole number within its bounds that the converters read, or
    /// null where the property may be null; the converters are opaque to schema generation, which would otherwise describe
    /// the record behind them.
    /// </summary>
    private static JsonNode Paging(
        AIJsonSchemaCreateContext context,
        JsonNode node)
    {
        var maximum = context.TypeInfo.Type == typeof(Page) ? Page.Maximum : context.TypeInfo.Type == typeof(PageSize) ? PageSize.Maximum : 0;
        if (maximum == 0) return node;

        JsonNode type = context.PropertyInfo is { IsSetNullable: true } ? new JsonArray("integer", "null") : "integer";
        return new JsonObject { ["type"] = type, ["minimum"] = 1, ["maximum"] = maximum };
    }

    /// <summary>A Result's value as JSON, or its ApiError as text starting with the error's code.</summary>
    private static object Answer(object outcome)
    {
        var type = outcome.GetType();
        var definition = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        var isOld = definition == typeof(Result<,>);
        if (!isOld && definition != typeof(Result<>)) return JsonSerializer.SerializeToElement(outcome, type, Json);

        var unwrapped = typeof(UseCaseFunction).GetMethod(
            isOld ? nameof(OldUnwrapped) : nameof(Unwrapped),
            BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException($"{nameof(UseCaseFunction)} has no method to unwrap a {definition}.");
        return unwrapped.MakeGenericMethod(type.GetGenericArguments()).Invoke(null, [outcome])
            ?? throw new InvalidOperationException("A result was unwrapped to nothing.");
    }

    /// <remarks>The error is matched first: a value type such as <c>object</c> would match an error too.</remarks>
    private static object Unwrapped<T>(Result<T> outcome)
        where T : notnull =>
        outcome switch
        {
            ApiError(var code, var message, _) => $"Failed: {code}: {message}",
            T value => JsonSerializer.SerializeToElement(value, Json),
        };

    /// <summary>The answer of a handler that still returns the old <c>Result&lt;T, ApiError&gt;</c>, until fabric 0.14.0 removes it.</summary>
    /// <remarks>Read by the result's own flag, not its cases: its value may be an <see cref="ApiError"/>, or of the error's type.</remarks>
    private static object OldUnwrapped<T, TError>(Result<T, TError> outcome)
        where T : notnull
        where TError : notnull =>
        outcome.Match<object>(
            value => JsonSerializer.SerializeToElement(value, Json),
            error => $"Failed: {OldError(error)}");

    private static string OldError(object error) =>
        error is ApiError(var code, var message, _)
            ? $"{code}: {message}"
            : JsonSerializer.Serialize(error, error.GetType(), Json);

    /// <summary>
    /// The record's schema, in one pass: an <see cref="Option{T}"/> property is written as its value's schema (the
    /// converter is opaque to schema generation), then made <c>anyOf: [value, {"type": "null"}]</c>. Wrapping moves the
    /// value one level down, so every <c>$ref</c> into it is rebased to where it now is. A confirmed command's schema
    /// allows no other argument (<c>additionalProperties: false</c>), since a call with one is refused.
    /// </summary>
    private static JsonElement Schema(
        Type request,
        bool confirmed)
    {
        List<string[]> optional = [];
        var inference = new AIJsonSchemaCreateOptions
        {
            TransformSchemaNode = (context, node) =>
            {
                node = Paging(context, node);
                if (context.PropertyInfo?.AttributeProvider is not PropertyInfo { PropertyType: var type } || !OptionJsonConverterFactory.IsOption(type))
                {
                    return node;
                }

                optional.Add(context.Path.ToArray());
                return new JsonObject { ["anyOf"] = new JsonArray(node, new JsonObject { ["type"] = "null" }) };
            },
        };
        var schema = JsonSerializer.SerializeToNode(AIJsonUtilities.CreateJsonSchema(
            request,
            serializerOptions: SchemaJson,
            inferenceOptions: inference))
            ?? throw new InvalidOperationException($"{request.Name} has no schema.");
        Rebase(schema, optional);
        if (confirmed && schema is JsonObject closed)
        {
            closed["additionalProperties"] = false;
        }

        return JsonSerializer.SerializeToElement(schema);
    }

    /// <summary>
    /// An <see cref="Option{T}"/> argument must be present, <c>null</c> when absent, even when its constructor parameter
    /// has a default: a model that leaves it out has not said it is absent.
    /// </summary>
    private static void OptionsAreRequired(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object) return;

        foreach (var property in typeInfo.Properties.Where(property => OptionJsonConverterFactory.IsOption(property.PropertyType)))
        {
            property.IsRequired = true;
        }
    }

    /// <summary>
    /// Reads an acting person (<see cref="ActingPersonAttribute"/>) from the Guid the caller's subject is written as,
    /// through the value object's own <c>From(Guid)</c>.
    /// </summary>
    private static void ActingPersonsFromTheirGuid(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object) return;

        foreach (var property in typeInfo.Properties.Where(property => IsActingPerson(property) && DispatcherTool.IsGuidValueObject(property.PropertyType)))
        {
            property.CustomConverter = (JsonConverter?)Activator.CreateInstance(typeof(ValueObjectJsonConverter<,>).MakeGenericType(
                property.PropertyType,
                typeof(Guid)))
                ?? throw new InvalidOperationException($"No value-object converter could be made for {property.PropertyType}.");
        }
    }

    /// <summary>Leaves every acting person (<see cref="ActingPersonAttribute"/>) out of the schema: the model never fills one.</summary>
    private static void ActingPersonsLeftOut(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object) return;

        for (var index = typeInfo.Properties.Count - 1; index >= 0; index--)
        {
            if (IsActingPerson(typeInfo.Properties[index]))
            {
                typeInfo.Properties.RemoveAt(index);
            }
        }
    }

    private static bool IsActingPerson(JsonPropertyInfo property) => property.AttributeProvider is PropertyInfo info && DispatcherTool.IsActingPerson(info);

    /// <summary>Describes an <see cref="Option{T}"/> property as a property of its value's type, for the schema only.</summary>
    private static void OptionsAsTheirValues(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Kind != JsonTypeInfoKind.Object) return;

        for (var index = 0; index < typeInfo.Properties.Count; index++)
        {
            var property = typeInfo.Properties[index];
            if (!OptionJsonConverterFactory.IsOption(property.PropertyType)) continue;

            var value = typeInfo.CreateJsonPropertyInfo(property.PropertyType.GetGenericArguments()[0], property.Name);
            value.AttributeProvider = property.AttributeProvider;
            value.IsRequired = true;
            value.IsGetNullable = false;
            value.IsSetNullable = false;
            value.Get = _ => null;
            value.Set = (_, _) => { };
            typeInfo.Properties[index] = value;
        }
    }

    /// <summary>
    /// Points every <c>$ref</c> that passes through a wrapped property at the value inside its <c>anyOf</c>:
    /// <c>#/properties/pair/properties/first</c> becomes <c>#/properties/pair/anyOf/0/properties/first</c>.
    /// </summary>
    private static void Rebase(
        JsonNode? node,
        List<string[]> optional)
    {
        if (node is JsonArray array)
        {
            foreach (var item in array)
            {
                Rebase(item, optional);
            }
        }

        if (node is not JsonObject schema) return;

        if (schema["$ref"] is JsonValue reference && reference.GetValue<string>() is var pointer && pointer.StartsWith(
            "#/",
            StringComparison.Ordinal))
        {
            var segments = pointer[2..].Split('/');
            List<string> rebased = [];
            for (var index = 0; index < segments.Length; index++)
            {
                rebased.Add(segments[index]);
                if (optional.Any(path => path.AsSpan().SequenceEqual(segments.AsSpan(0, index + 1))))
                {
                    rebased.Add("anyOf");
                    rebased.Add("0");
                }
            }

            schema["$ref"] = "#/" + string.Join('/', rebased);
        }

        foreach (var (_, child) in schema)
        {
            Rebase(child, optional);
        }
    }

    /// <summary><c>FindInvoice</c> becomes <c>find_invoice</c>.</summary>
    private static string SnakeCase(string name)
    {
        var snake = new StringBuilder();
        foreach (var character in name)
        {
            if (char.IsUpper(character) && snake.Length > 0)
            {
                snake.Append('_');
            }

            snake.Append(char.ToLowerInvariant(character));
        }

        return snake.ToString();
    }
}

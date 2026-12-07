using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Evals;

/// <summary>
/// The model in front of the assistant's agent in an eval, keeping the tool calls of its latest response (#616 T23):
/// when a run ends asking the user to confirm a call, Microsoft.Extensions.AI hands back only the calls that need
/// confirming and holds back the rest of that turn, so what the model asked for in that turn is read here. Disposing it
/// leaves the model it passes requests to to its owner.
/// </summary>
public sealed class AssistantEvalModel(IChatClient inner) : IChatClient
{
    private List<FunctionCallContent> latestCalls = [];

    /// <summary>The tool calls of the model's latest response, in the order it made them.</summary>
    public IReadOnlyList<FunctionCallContent> LatestCalls => latestCalls;

    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        var response = await inner.GetResponseAsync(messages, options, cancellationToken);
        latestCalls = [.. response.Messages.SelectMany(message => message.Contents).OfType<FunctionCallContent>()];
        return response;
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        List<FunctionCallContent> calls = [];
        await foreach (var update in inner.GetStreamingResponseAsync(messages, options, cancellationToken))
        {
            calls.AddRange(update.Contents.OfType<FunctionCallContent>());
            yield return update;
        }

        latestCalls = calls;
    }

    public object? GetService(
        Type serviceType,
        object? serviceKey = null)
    {
        Ensure.That(serviceType).IsNotNull();

        if (serviceKey is null && serviceType.IsInstanceOfType(this)) return this;

        return inner.GetService(serviceType, serviceKey);
    }

    public void Dispose()
    {
    }
}

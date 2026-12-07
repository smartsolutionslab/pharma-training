using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// A model in front of another that keeps every request's messages and options before passing it on, so a test of a
/// run that calls tools can read what the model was told on each request.
/// </summary>
public sealed class RecordingChatClient(IChatClient inner) : DelegatingChatClient(inner)
{
    private readonly List<IReadOnlyList<ChatMessage>> requests = [];

    private readonly List<ChatOptions?> options = [];

    /// <summary>The messages of every request, in the order they came.</summary>
    public IReadOnlyList<IReadOnlyList<ChatMessage>> Requests => requests;

    /// <summary>The options of every request, in the order they came.</summary>
    public IReadOnlyList<ChatOptions?> Options => options;

    public override Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Record(messages, options);
        return base.GetResponseAsync(requests[^1], options, cancellationToken);
    }

    public override IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Record(messages, options);
        return base.GetStreamingResponseAsync(requests[^1], options, cancellationToken);
    }

    private void Record(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options)
    {
        Ensure.That(messages).IsNotNull();

        requests.Add([.. messages]);
        this.options.Add(options);
    }
}

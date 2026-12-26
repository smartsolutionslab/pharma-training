using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Queries;

/// <summary>
/// The model of a run that calls several tools at once: asked first, it calls every one of <paramref name="calls"/> in
/// one answer; given their results, it answers <paramref name="answer"/>. No test calls a real model.
/// </summary>
public sealed class ScriptedToolCallsChatClient(
    IReadOnlyList<FunctionCallContent> calls,
    string answer) : IChatClient
{
    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        Ensure.That(messages).IsNotNull();

        if (messages.SelectMany(message => message.Contents).OfType<FunctionResultContent>().Any())
        {
            var chatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, answer));
            return Task.FromResult(chatResponse);
        }

        var otherChatResponse = new ChatResponse(new ChatMessage(ChatRole.Assistant, [.. calls]));
        return Task.FromResult(otherChatResponse);
    }

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var response = await GetResponseAsync(messages, options, cancellationToken);
        foreach (var update in response.ToChatResponseUpdates())
        {
            yield return update;
        }
    }

    public object? GetService(
        Type serviceType,
        object? serviceKey = null)
    {
        Ensure.That(serviceType).IsNotNull();

        return serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
    }

    public void Dispose()
    {
    }
}

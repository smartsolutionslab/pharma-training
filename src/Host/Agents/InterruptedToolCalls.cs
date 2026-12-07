using Microsoft.Extensions.AI;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// A run can end while the model has a tool call open (a network drop, a refused run, a closed tab), and the browser sends
/// the whole conversation with the next run, so its history can hold an assistant message whose tool call no tool message
/// answers. The provider's chat-completions contract refuses that history with 400, and neither AG-UI, Agent Framework
/// nor the OpenAI adapter repairs it, so the host does before any agent sees it, whichever client sent it: every call left
/// unanswered gets a tool message saying it was interrupted, right after the calls it answers, or the result the host
/// gives it by call id (a call the user did not confirm, <see cref="AgentConfirmations"/>). The call stays, so the model
/// knows it tried and got nothing, as the panel shows it.
/// </summary>
public static class InterruptedToolCalls
{
    /// <summary>The result an interrupted call gets, for the model to read.</summary>
    public const string Result = "The call was interrupted before it returned a result; nothing is known of its outcome.";

    extension(IReadOnlyList<ChatMessage> messages)
    {
        /// <summary>The conversation with a tool message for every tool call no tool message after it answers; as it was otherwise.</summary>
        public List<ChatMessage> WithInterruptedCallsAnswered() => messages.WithInterruptedCallsAnswered(
            new Dictionary<string, string>(StringComparer.Ordinal));

        /// <summary>
        /// The conversation with a tool message for every tool call no tool message after it answers, with the result
        /// <paramref name="results"/> holds for its call id, or <see cref="Result"/>; as it was otherwise.
        /// </summary>
        public List<ChatMessage> WithInterruptedCallsAnswered(IReadOnlyDictionary<string, string> results)
        {
            Ensure.That(messages).IsNotNull();
            Ensure.That(results).IsNotNull();

            List<ChatMessage> repaired = [];
            var index = 0;
            while (index < messages.Count)
            {
                var message = messages[index++];
                repaired.Add(message);
                List<FunctionCallContent> calls = [.. message.Contents.OfType<FunctionCallContent>()];
                if (message.Role != ChatRole.Assistant || calls.Count == 0) continue;

                // The tool messages that follow the calls answer them; a call none of them answers was interrupted.
                HashSet<string> answered = [with(StringComparer.Ordinal)];
                while (index < messages.Count && messages[index].Role == ChatRole.Tool)
                {
                    answered.UnionWith(messages[index].Contents.OfType<FunctionResultContent>().Select(result => result.CallId));
                    repaired.Add(messages[index++]);
                }

                List<AIContent> interrupted = [.. calls
                    .Where(call => !answered.Contains(call.CallId))
                    .Select(call => new FunctionResultContent(
                        call.CallId,
                        results.TryGetValue(call.CallId, out var result) ? result : Result))];
                if (interrupted.Count > 0)
                {
                    repaired.Add(new ChatMessage(ChatRole.Tool, interrupted));
                }
            }

            return repaired;
        }
    }
}

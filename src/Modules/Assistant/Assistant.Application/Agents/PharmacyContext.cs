using Microsoft.Extensions.AI;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Agents;

/// <summary>
/// The selected pharmacy as the assistant's model reads it (#616 D12): one user-role message before the conversation,
/// <c>&lt;context&gt;</c> around <c>selected-pharmacy: &lt;guid&gt;</c>, never in the instructions. The panel's run and a
/// question to the assistant put it the same way.
/// </summary>
public static class PharmacyContext
{
    /// <summary>
    /// The conversation with the pharmacy's context message before it, when there is a pharmacy; the conversation alone
    /// otherwise.
    /// </summary>
    public static IReadOnlyList<ChatMessage> Before(
        PharmacyIdentifier? pharmacy,
        IEnumerable<ChatMessage> conversation)
    {
        Ensure.That(conversation).IsNotNull();

        List<ChatMessage> messages = [];
        if (pharmacy is not null)
        {
            messages.Add(new ChatMessage(
                ChatRole.User,
                $"<context>\nselected-pharmacy: {pharmacy.Value:D}\n</context>"));
        }

        messages.AddRange(conversation);
        return messages;
    }
}

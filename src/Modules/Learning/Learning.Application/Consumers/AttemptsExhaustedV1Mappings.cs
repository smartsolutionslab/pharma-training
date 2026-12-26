using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="AttemptsExhaustedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class AttemptsExhaustedV1Mappings
{
    extension(AttemptsExhaustedV1 message)
    {
        public ExhaustionNotice ToExhaustionNotice() => ExhaustionNotice.From(message.Metadata.EventIdentifier);
    }
}

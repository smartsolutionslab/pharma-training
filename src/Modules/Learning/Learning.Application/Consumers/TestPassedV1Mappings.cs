using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.Consumers;

/// <summary>What Learning reads from <see cref="TestPassedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class TestPassedV1Mappings
{
    extension(TestPassedV1 message)
    {
        /// <summary>When the test was passed.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.PassedAt);
    }
}

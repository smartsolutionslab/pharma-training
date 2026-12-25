using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>What Certification reads from <see cref="TestPassedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class TestPassedV1Mappings
{
    extension(TestPassedV1 message)
    {
        public AttemptId ToAttemptId() => AttemptId.From(message.AttemptId);

        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);

        public CourseVersionId ToCourseVersionId() => CourseVersionId.From(message.CourseVersionId);

        public ScorePercent ToScorePercent() => ScorePercent.From(message.ScorePercent);

        /// <summary>When the test was passed.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.PassedAt);
    }
}

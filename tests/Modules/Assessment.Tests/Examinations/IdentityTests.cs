using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Examinations;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Examinations;

public class IdentityTests
{
    [Theory]
    [InlineData(nameof(AttemptIdentifier))]
    [InlineData(nameof(LearningSessionIdentifier))]
    [InlineData(nameof(PersonIdentifier))]
    [InlineData(nameof(CourseIdentifier))]
    [InlineData(nameof(CourseVersionIdentifier))]
    [InlineData(nameof(QuestionVersionIdentifier))]
    [InlineData(nameof(AnswerOptionIdentifier))]
    [InlineData(nameof(ChapterIdentifier))]
    public void Every_identity_refuses_an_empty_guid(string identity) =>
        Should.Throw<GuardException>(FromEmpty(identity));

    private static Action FromEmpty(string identity) =>
        identity switch
        {
            nameof(AttemptIdentifier) => () => AttemptIdentifier.From(Guid.Empty),
            nameof(LearningSessionIdentifier) => () => LearningSessionIdentifier.From(Guid.Empty),
            nameof(PersonIdentifier) => () => PersonIdentifier.From(Guid.Empty),
            nameof(CourseIdentifier) => () => CourseIdentifier.From(Guid.Empty),
            nameof(CourseVersionIdentifier) => () => CourseVersionIdentifier.From(Guid.Empty),
            nameof(QuestionVersionIdentifier) => () => QuestionVersionIdentifier.From(Guid.Empty),
            nameof(AnswerOptionIdentifier) => () => AnswerOptionIdentifier.From(Guid.Empty),
            nameof(ChapterIdentifier) => () => ChapterIdentifier.From(Guid.Empty),
            _ => throw new InvalidOperationException($"{identity} is no identity of the examination."),
        };
}

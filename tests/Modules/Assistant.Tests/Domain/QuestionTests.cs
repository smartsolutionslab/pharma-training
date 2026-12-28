using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Domain.Questions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Tests.Domain;

public sealed class QuestionTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(1000, true)]
    [InlineData(1001, false)]
    public void A_search_can_be_asked_with_1_to_1000_characters(
        int length,
        bool canBeAsked) =>
        SearchQuestion.From(new string('a', length)).CanBeAsked.ShouldBe(canBeAsked);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(4000, true)]
    [InlineData(4001, false)]
    public void The_assistant_can_be_asked_with_1_to_4000_characters(
        int length,
        bool canBeAsked) =>
        AssistantQuestion.From(new string('a', length)).CanBeAsked.ShouldBe(canBeAsked);

    [Fact]
    public void Whitespace_asks_nothing()
    {
        SearchQuestion.From(" \t ").CanBeAsked.ShouldBeFalse();
        AssistantQuestion.From(" \t ").CanBeAsked.ShouldBeFalse();
    }

    [Fact]
    public void A_missing_question_is_refused()
    {
        Should.Throw<GuardException>(() => SearchQuestion.From(null!));
        Should.Throw<GuardException>(() => AssistantQuestion.From(null!));
    }

    [Fact]
    public void A_question_reads_as_it_was_written()
    {
        SearchQuestion.From(" Insulin? ").ToString().ShouldBe(" Insulin? ");
        AssistantQuestion.From(" Insulin? ").ToString().ShouldBe(" Insulin? ");
    }
}

using System.Net;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>What a caller gets wrong in a question it sends, refused before anything is loaded, each with its own code.</summary>
public class QuestionRequestFailuresTests
{
    [Fact]
    public void A_question_text_that_is_none_is_a_bad_request()
    {
        var failure = CourseVersionFailures.InvalidQuestionText();

        failure.ShouldBe(new InvalidQuestionText());
        failure.Code.ShouldBe("editorial.invalid-question-text");
        failure.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public void A_question_type_that_is_none_is_a_bad_request()
    {
        var failure = CourseVersionFailures.InvalidQuestionType();

        failure.ShouldBe(new InvalidQuestionType());
        failure.Code.ShouldBe("editorial.invalid-question-type");
        failure.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public void Answer_options_that_are_none_are_a_bad_request()
    {
        var failure = CourseVersionFailures.InvalidAnswers();

        failure.ShouldBe(new InvalidAnswers());
        failure.Code.ShouldBe("editorial.invalid-answer-options");
        failure.Status.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public void An_answer_text_that_is_none_is_a_bad_request()
    {
        var failure = CourseVersionFailures.InvalidAnswerText();

        failure.ShouldBe(new InvalidAnswerText());
        failure.Code.ShouldBe("editorial.invalid-answer-text");
        failure.Status.ShouldBe(HttpStatusCode.BadRequest);
    }
}

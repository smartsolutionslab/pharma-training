using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// The aggregate's collections change only through its methods (#681): what <see cref="CourseVersion.Chapters"/>,
/// <see cref="CourseVersion.Questions"/> and <see cref="Question.Options"/> hand out is a read-only view, so a caller that
/// casts it back to a list cannot add to the version behind its rules.
/// </summary>
public sealed class CourseVersionReadOnlyCollectionsTests
{
    [Fact]
    public void The_chapters_cannot_be_changed_through_a_cast()
    {
        var version = ReadyToSubmit();
        var chapter = version.Chapters[0];

        version.Chapters.ShouldNotBeAssignableTo<List<Chapter>>();
        Should.Throw<NotSupportedException>(() => ((IList<Chapter>)version.Chapters).Add(chapter));
        version.Chapters.Count(each => each == chapter).ShouldBe(1);
    }

    [Fact]
    public void The_questions_cannot_be_changed_through_a_cast()
    {
        var version = ReadyToSubmit();
        var question = version.Questions[0];

        version.Questions.ShouldNotBeAssignableTo<List<Question>>();
        Should.Throw<NotSupportedException>(() => ((IList<Question>)version.Questions).Add(question));
    }

    [Fact]
    public void A_questions_options_cannot_be_changed_through_a_cast()
    {
        var question = ReadyToSubmit().Questions[0];
        var options = question.Options.Count;

        question.Options.ShouldNotBeAssignableTo<List<AnswerOption>>();
        Should.Throw<NotSupportedException>(() => ((IList<AnswerOption>)question.Options).Add(question.Options[0]));
        question.Options.Count.ShouldBe(options);
    }
}

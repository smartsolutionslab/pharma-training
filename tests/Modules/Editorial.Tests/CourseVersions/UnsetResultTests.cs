using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;
using static SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions.CourseVersionBuilder;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.CourseVersions;

/// <summary>
/// A result nobody set holds neither a value nor an error. It is a bug, and must stop the use case rather than pass for
/// a success, as it would where only the error is asked for.
/// </summary>
public sealed class UnsetResultTests
{
    [Fact]
    public void An_unset_answer_of_a_course_version_throws() =>
        Should.Throw<InvalidOperationException>(() => default(Result<Unit, DomainError>).WithApiErrors());

    [Fact]
    public void An_unset_answer_of_a_workflow_step_throws() =>
        Should.Throw<InvalidOperationException>(() => default(Result<Unit, CourseVersionWorkflowError>).WithApiErrors());

    [Fact]
    public async Task A_change_that_answers_nothing_throws_and_commits_nothing()
    {
        var version = Draft();
        var store = new InMemoryCourseVersionStore();
        store.Stored.Add(version);

        await Should.ThrowAsync<InvalidOperationException>(() => store.ChangeAsync(
            store,
            version.Id,
            _ => default(Result<Unit>),
            TestContext.Current.CancellationToken));

        store.Commits.ShouldBe(0);
    }
}

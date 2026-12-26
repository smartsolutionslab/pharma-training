using SmartSolutionsLab.PharmaTraining.Contracts.Learning;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Learning;

public class LearningEventsTests
{
    [Fact]
    public void LearningSessionStartedV1_survives_the_wire()
    {
        var learningSessionStarted = new LearningSessionStartedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7());
        Wire.ShouldSurviveTheWire(learningSessionStarted);
    }

    [Fact]
    public void ContentCompletedV1_survives_the_wire()
    {
        var contentCompleted = new ContentCompletedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7());
        Wire.ShouldSurviveTheWire(contentCompleted);
    }

    /// <summary>#547: Learning asks Editorial for a version's content again by the version's id alone (docs/adr/0054).</summary>
    [Fact]
    public void LearningCourseVersionContentRequestedV1_survives_the_wire()
    {
        var version = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new LearningCourseVersionContentRequestedV1(version));

        json.ShouldContain(version.ToString());
    }

    /// <summary>#695: Learning announces its step of an erasure by the erasure's id alone.</summary>
    [Fact]
    public void LearningErasureCompletedV1_survives_the_wire()
    {
        var id = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new LearningErasureCompletedV1(id));

        json.ShouldContain($"\"erasureId\":\"{id}\"");
    }
}

using SmartSolutionsLab.PharmaTraining.Contracts.Learning;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Learning;

public class LearningEventsTests
{
    [Fact]
    public void LearningSessionStartedV1_survives_the_wire()
    {
        Wire.ShouldSurviveTheWire(new LearningSessionStartedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7()));
    }

    [Fact]
    public void ContentCompletedV1_survives_the_wire()
    {
        Wire.ShouldSurviveTheWire(new ContentCompletedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7()));
    }

    /// <summary>#547: Learning asks Editorial for a version's content again by the version's id alone (docs/adr/0054).</summary>
    [Fact]
    public void LearningCourseVersionContentRequestedV1_survives_the_wire()
    {
        var version = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new LearningCourseVersionContentRequestedV1(version));

        json.ShouldContain(version.ToString());
    }
}

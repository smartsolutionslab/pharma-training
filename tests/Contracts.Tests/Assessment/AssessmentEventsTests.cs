using SmartSolutionsLab.PharmaTraining.Contracts.Assessment;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Assessment;

public class AssessmentEventsTests
{
    [Fact]
    public void TestPassedV1_survives_the_wire()
    {
        var testPassed = new TestPassedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            90,
            new DateTimeOffset(2026, 11, 21, 10, 45, 0, TimeSpan.FromHours(1)));
        Wire.ShouldSurviveTheWire(testPassed);
    }

    [Fact]
    public void TestFailedV1_survives_the_wire()
    {
        var testFailed = new TestFailedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            2);
        Wire.ShouldSurviveTheWire(testFailed);
    }

    [Fact]
    public void AttemptsExhaustedV1_survives_the_wire()
    {
        var attemptsExhausted = new AttemptsExhaustedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            [Guid.CreateVersion7(), Guid.CreateVersion7()]);
        Wire.ShouldSurviveTheWire(attemptsExhausted);
    }

    /// <summary>#547: Assessment asks Editorial for a version's test definition again by the version's id alone (docs/adr/0054).</summary>
    [Fact]
    public void AssessmentTestDefinitionRequestedV1_survives_the_wire()
    {
        var version = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new AssessmentTestDefinitionRequestedV1(version));

        json.ShouldContain(version.ToString());
    }
}

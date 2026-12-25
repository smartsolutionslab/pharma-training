using SmartSolutionsLab.PharmaTraining.Contracts.Compliance;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests.Compliance;

public class ComplianceEventsTests
{
    [Fact]
    public void CourseAssignedV1_survives_the_wire()
    {
        var courseAssigned = new CourseAssignedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateOnly(2026, 12, 31));
        Wire.ShouldSurviveTheWire(courseAssigned);
    }

    [Fact]
    public void AssignmentCompletedV1_survives_the_wire()
    {
        var assignmentCompleted = new AssignmentCompletedV1(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            new DateTimeOffset(2027, 1, 5, 14, 15, 0, TimeSpan.FromHours(1)),
            true);
        Wire.ShouldSurviveTheWire(assignmentCompleted);
    }

    [Fact]
    public void AssignmentFollowUpRequestedV1_survives_the_wire()
    {
        Wire.ShouldSurviveTheWire(new AssignmentFollowUpRequestedV1(Guid.CreateVersion7()));
    }

    /// <summary>#695: Compliance announces its step of an erasure by the erasure's id alone.</summary>
    [Fact]
    public void ComplianceErasureCompletedV1_survives_the_wire()
    {
        var id = Guid.CreateVersion7();

        var json = Wire.ShouldSurviveTheWire(new ComplianceErasureCompletedV1(id));

        json.ShouldContain($"\"erasureId\":\"{id}\"");
    }
}

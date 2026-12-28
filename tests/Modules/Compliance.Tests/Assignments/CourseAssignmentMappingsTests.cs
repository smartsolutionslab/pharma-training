using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Commands.AssignCourse;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.DTOs;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Tests.Assignments;

/// <summary>A batch becomes its DTO in one place, <c>CourseAssignmentMappings</c>: identifiers per assigned person, a code and a message per refused one.</summary>
public class CourseAssignmentMappingsTests
{
    [Fact]
    public void A_batch_maps_each_assigned_and_refused_learner_with_its_code_and_message()
    {
        var anna = PersonIdentifier.From(Guid.CreateVersion7());
        var ben = PersonIdentifier.From(Guid.CreateVersion7());
        var clara = PersonIdentifier.From(Guid.CreateVersion7());
        var annasAssignment = AssignmentIdentifier.New();
        var bensAssignment = AssignmentIdentifier.New();
        var refusal = AssignmentFailures.AlreadyActive(AssignmentErrors.AlreadyActive(
            clara,
            CourseIdentifier.From(Guid.CreateVersion7())));
        IReadOnlyList<LearnerAssigned> assigned =
        [
            new LearnerAssigned(anna, annasAssignment),
            new LearnerAssigned(ben, bensAssignment),
        ];
        IReadOnlyList<LearnerRefused> refused = [new LearnerRefused(clara, refusal)];
        var batch = new AssignmentBatch(assigned, refused);

        var dto = batch.ToDto();

        IReadOnlyList<ComplianceAssignedLearnerDto> expected =
        [
            new ComplianceAssignedLearnerDto(anna.Value, annasAssignment.Value),
            new ComplianceAssignedLearnerDto(ben.Value, bensAssignment.Value),
        ];
        dto.Assigned.ShouldBe(expected);
        IReadOnlyList<ComplianceRefusedLearnerDto> expectedComplianceRefusedLearnerDtos =
        [
            new ComplianceRefusedLearnerDto(
                clara.Value,
                "compliance.assignment-already-active",
                refusal.Message),
        ];
        dto.Refused.ShouldBe(expectedComplianceRefusedLearnerDtos);
    }

    [Fact]
    public void An_empty_batch_maps_to_empty_lists()
    {
        var dto = new AssignmentBatch([], []).ToDto();

        dto.Assigned.ShouldBeEmpty();
        dto.Refused.ShouldBeEmpty();
    }
}

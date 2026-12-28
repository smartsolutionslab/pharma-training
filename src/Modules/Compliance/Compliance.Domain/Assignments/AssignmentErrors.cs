using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

/// <summary>
/// The factories of the assignment's errors. The steps' errors return the union; AlreadyActive returns DomainError, since
/// no aggregate method returns it: the Application checks it across aggregates.
/// </summary>
public static class AssignmentErrors
{
    public static AssignmentError DueDateInThePast(DueDate dueDate) => new DueDateInThePast(dueDate);

    public static AssignmentError DueDateTooFar(DueDate dueDate) => new DueDateTooFar(dueDate);

    public static AssignmentError NotActive(
        AssignmentIdentifier assignment,
        AssignmentStatus status) => new AssignmentNotActive(assignment, status);

    public static AssignmentError CertificatePredatesAssignment(
        AssignmentIdentifier assignment,
        CertificateIdentifier certificate) =>
        new CertificatePredatesAssignment(assignment, certificate);

    public static DomainError AlreadyActive(
        PersonIdentifier learner,
        CourseIdentifier course) => new AssignmentAlreadyActive(learner, course);
}

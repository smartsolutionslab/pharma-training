using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.DTOs;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assistant.Application.Commands.AssignCourse;

/// <summary>
/// Assigns a course of the catalog to members of a pharmacy, through Compliance as the caller (#616 D20): the
/// assistant's confirmed command <c>assign_course</c>, which runs only once the user confirmed the exact call in the agent
/// panel. It names the course by its title and the learners by their names, not by ids, so the user can check what they
/// confirm by reading it, and the model never needs the pharmacy's member list. The pharmacy is no person, so the model
/// fills it; the learners are people the caller chooses.
/// </summary>
public sealed record AssignCourse(
    Guid Pharmacy,
    string CourseTitle,
    [ChosenPerson("AssignCourseHandler resolves each name to exactly one active member through Compliance's member list, which requires the caller may assign courses in the pharmacy, and Compliance's assign endpoint checks that again")]
    IReadOnlyList<string> Learners,
    DateOnly DueDate,
    int? RecurrenceMonths) : ICommand<Result<AssistantCourseAssignmentDto, ApiError>>
{
    /// <summary>The longest course title, and the longest learner's name, the command takes.</summary>
    public const int MaximumTextLength = 200;

    /// <summary>The most learners one assignment takes, as Compliance's.</summary>
    public const int MaximumLearners = 100;
}

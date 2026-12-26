using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

internal static class DueDateMappings
{
    extension(DateOnly date)
    {
        public DueDate ToDueDate() => DueDate.From(date);
    }
}

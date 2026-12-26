using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Api.Endpoints;

internal static class RecurrenceIntervalMappings
{
    extension(int months)
    {
        public bool TryToRecurrenceInterval([NotNullWhen(true)] out RecurrenceInterval? recurrence) =>
            RecurrenceInterval.TryFrom(months, out recurrence);
    }
}

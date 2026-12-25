using System.Diagnostics.CodeAnalysis;
using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Api.Endpoints;

internal static class EditorialAnswerOptionRequestMappings
{
    extension(EditorialAnswerOptionRequest option)
    {
        public bool TryToAnswerText([NotNullWhen(true)] out AnswerText? answer) =>
            AnswerText.TryFrom(option.Text, out answer);
    }
}

using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Domain.CourseVersions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.DTOs;

/// <summary>A test blueprint as the module's endpoints answer it.</summary>
public static class TestBlueprintMappings
{
    extension(TestBlueprint blueprint)
    {
        public EditorialTestBlueprintDto ToDto()
        {
            Ensure.That(blueprint).IsNotNull();
            return new EditorialTestBlueprintDto(
                blueprint.Questions.Value,
                blueprint.PassingScore.Value,
                blueprint.Validity.Value);
        }
    }
}

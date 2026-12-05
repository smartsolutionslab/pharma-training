namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;

public static class PermissionMappings
{
    extension(string policyName)
    {
        /// <summary>The permission a module's policy name stands for.</summary>
        public PermissionDto ToDto()
        {
            Ensure.That(policyName).IsNotNull();
            return new PermissionDto(policyName);
        }
    }
}

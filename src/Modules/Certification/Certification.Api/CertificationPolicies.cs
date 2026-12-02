using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Modules;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using Microsoft.AspNetCore.Authorization;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Api;

/// <summary>
/// The module's authorization policies, registered under the names in <see cref="CertificationPolicyNames"/>; its
/// endpoints name them. It registers none yet (ADR 0055).
/// </summary>
public sealed class CertificationPolicies : IModulePolicies
{
    public void AddPolicies(AuthorizationBuilder policies)
    {
        Ensure.That(policies).IsNotNull();
    }
}

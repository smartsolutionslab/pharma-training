namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

/// <summary>
/// The names of the module's authorization policies, each <c>certification.&lt;permission&gt;</c>. They live here, in
/// Application, so a request can name one; <c>CertificationPolicies</c> in the Api project registers them. The
/// module declares none: its sample's <c>certification.manage</c> went with the sample (ADR 0054).
/// </summary>
public static class CertificationPolicyNames
{
}

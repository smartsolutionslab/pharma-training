using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

internal static class CallerMappings
{
    extension(Caller caller)
    {
        /// <summary>The caller's address, and whether their token says it is verified.</summary>
        public AccountEmail ToAccountEmail(bool verified) => AccountEmail.From(caller.Email, verified);
    }
}

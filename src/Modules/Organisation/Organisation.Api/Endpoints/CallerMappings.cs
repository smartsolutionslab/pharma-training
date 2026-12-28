using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.AcceptInvitation;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application.Commands.RegisterPharmacy;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Api.Endpoints;

/// <summary>
/// The commands a person sends with their name and address, which the token alone says. The verified address is the only
/// proof that the caller holds it; the use case refuses an unverified one.
/// </summary>
internal static class CallerMappings
{
    extension(Caller caller)
    {
        public RegisterPharmacy ToRegisterPharmacy(
            PharmacyName name,
            JobFunction jobFunction,
            bool verified) =>
            new(name, jobFunction, caller.Person, caller.Name, caller.ToAccountEmail(verified));

        public AcceptInvitation ToAcceptInvitation(
            InvitationToken token,
            bool verified) =>
            new(token, caller.Person, caller.Name, caller.ToAccountEmail(verified));

        private AccountEmail ToAccountEmail(bool verified) =>
            AccountEmail.From(caller.Email, verified ? EmailVerification.Verified : EmailVerification.Unverified);
    }
}

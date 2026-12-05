using Aspire.Hosting.ApplicationModel;

namespace Aspire.Hosting;

/// <summary>The mail a service sends itself (the invitation, docs/adr/0004), through <see cref="MailServer"/>.</summary>
public static class MailSettings
{
    extension<T>(IResourceBuilder<T> service)
        where T : IResourceWithEnvironment
    {
        /// <summary>
        /// The connection string <c>mail</c>, in run mode as a reference to Mailpit's, published as the Key Vault secret
        /// composed from the <c>smtp-*</c> parameters, the sender, <c>Mail:From</c>, and the owner's address for alerts,
        /// <c>Mail:OwnerAddress</c> (#514).
        /// </summary>
        public IResourceBuilder<T> WithMail(
            MailServer mail,
            DeploymentSecrets secrets)
        {
            ArgumentNullException.ThrowIfNull(mail);

            return mail.ServeService(service, secrets);
        }
    }
}

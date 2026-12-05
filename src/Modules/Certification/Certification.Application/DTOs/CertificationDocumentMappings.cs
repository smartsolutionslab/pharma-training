using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.DTOs;

public static class CertificationDocumentMappings
{
    extension(BlobUrl url)
    {
        /// <summary>The read URL signed on a certificate's stored PDF.</summary>
        public CertificationDocumentUrlDto ToDto()
        {
            Ensure.That(url).IsNotNull();

            return new CertificationDocumentUrlDto(url.Url, url.ExpiresAt);
        }
    }
}

using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;

internal static class BlobNameMappings
{
    extension(BlobName name)
    {
        public DocumentReference ToDocumentReference() => DocumentReference.From(name.Value);
    }
}

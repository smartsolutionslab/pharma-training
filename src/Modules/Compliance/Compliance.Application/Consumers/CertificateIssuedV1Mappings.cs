using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Courses;
using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Application.Consumers;

/// <summary>What Compliance reads from <see cref="CertificateIssuedV1"/>, as its own values; one a value refuses is thrown by its factory.</summary>
internal static class CertificateIssuedV1Mappings
{
    extension(CertificateIssuedV1 message)
    {
        public CertificateId ToCertificateId() => CertificateId.From(message.CertificateId);

        public PersonId ToPersonId() => PersonId.From(message.PersonId);

        public CourseId ToCourseId() => CourseId.From(message.CourseId);

        /// <summary>When the certificate was issued.</summary>
        public Timestamp ToTimestamp() => Timestamp.From(message.IssuedAt);

        public CourseVersionId ToCourseVersionId() => CourseVersionId.From(message.CourseVersionId);
    }
}

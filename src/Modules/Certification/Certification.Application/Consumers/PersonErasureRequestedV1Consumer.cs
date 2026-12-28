using Microsoft.Extensions.Logging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Storage;
using SmartSolutionsLab.PharmaTraining.Contracts.Certification;
using SmartSolutionsLab.PharmaTraining.Contracts.Organisation;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Certificates;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.ErasedPersons;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Application.Consumers;

/// <summary>
/// Erases a person in Certification (#115) and announces it as <see cref="CertificationErasureCompletedV1"/>. It holds
/// the person (<see cref="IErasedPersonStore.HoldAsync"/>), tombstones them (an unknown person too, so a membership or
/// passed test arriving late is dropped), and splits their certificates at Certification's clock: a certificate is
/// <b>retained</b> while some membership of theirs covers its issue (start inclusive, end exclusive, docs/adr/0032) and
/// that membership's pharmacy still keeps it for its own retention period (<see cref="Certificate.IsKeptByPharmaciesAt"/>,
/// docs/adr/0034, 0039), so it stays in a pharmacy's
/// view and export and answers the public verification, name and PDF included; every other one is <b>removed</b>
/// (<see cref="ErasedCertificates"/>, the rule the purge of retained certificates applies again later). The PDFs of the
/// removed ones are deleted first, each by its derived name whether or not one was stored (a render in
/// flight may write it), then their rows go with the commit, so a run that fails between the two leaves no PDF without
/// its row and the retry deletes what is left. The holder's name is forgotten on every membership of theirs, whose rows
/// stay: their periods choose the retained certificates. Before the commit it purges the stored membership messages
/// that hold their id; the purge runs on a connection of its own and commits by itself, so a redelivery purges again.
/// <para>
/// The person is held from the first read to the commit, as the membership, passed-test and document consumers hold
/// them, so none of them can slip a name, a certificate or a PDF between these reads and the tombstone.
/// </para>
/// <para>
/// It is idempotent by state, not by <c>Metadata.EventIdentifier</c>: a redelivery waits for the first under the hold,
/// keeps its tombstone, finds the removed certificates and the names gone, and announces the completion again, which
/// Organisation records once.
/// </para>
/// </summary>
public sealed partial class PersonErasureRequestedV1Consumer(
    ICertificateStore certificates,
    IMembershipStore memberships,
    IPharmacyRetentionStore retention,
    IErasedPersonStore erased,
    IBlobDeletes blobs,
    IPersonalMessagePurge purge,
    ICertificationUnitOfWork unitOfWork,
    TimeProvider time,
    ILogger<PersonErasureRequestedV1Consumer> logger)
{
    private readonly ICertificateStore certificates = certificates;
    private readonly IMembershipStore memberships = memberships;
    private readonly IPharmacyRetentionStore retention = retention;
    private readonly IErasedPersonStore erased = erased;
    private readonly IBlobDeletes blobs = blobs;
    private readonly IPersonalMessagePurge purge = purge;
    private readonly ICertificationUnitOfWork unitOfWork = unitOfWork;
    private readonly TimeProvider time = time;
    private readonly ILogger<PersonErasureRequestedV1Consumer> logger = logger;

    public async Task HandleAsync(
        PersonErasureRequestedV1 message,
        CancellationToken cancellationToken)
    {
        // Refused here, each by its name, so a poison message dead-letters with a reason that says which field.
        Ensure.That(message).IsNotNull();
        Ensure.That(message.ErasureId).IsNotEmpty();
        Ensure.That(message.PersonId).IsNotEmpty();

        var person = message.ToPersonIdentifier();
        var now = time.ToTimestamp();

        // Held before anything of the person is read, so a membership, passed test or render running at the same time
        // either commits before these reads (and is erased here) or waits and then finds the tombstone.
        await erased.HoldAsync(person, cancellationToken);
        var erasedBefore = await erased.IsErasedAsync(person, cancellationToken);
        if (!erasedBefore)
        {
            erased.Add(ErasedPerson.Of(person, now));
        }

        var held = await certificates.OfHolderAsync(person, cancellationToken);
        var persons = await memberships.OfPersonAsync(person, cancellationToken);
        var endings = await memberships.EndingsOfPersonAsync(person, cancellationToken);

        var removed = await ErasedCertificates.NoLongerKeptAsync(
            held,
            persons,
            endings,
            retention,
            now,
            cancellationToken);
        await ErasedCertificates.RemoveAsync(removed, blobs, certificates, cancellationToken);

        foreach (var membership in persons)
        {
            membership.EraseHolderName();
        }

        await purge.PurgeAsync(person.Value, PersonalMessages.Types, cancellationToken);

        await unitOfWork.PublishAsync(new CertificationErasureCompletedV1(message.ErasureId));
        await unitOfWork.CommitAsync(cancellationToken);
        // A redelivery finds the person tombstoned and announces again, but it is no second erasure.
        if (!erasedBefore)
        {
            CertificatesErased(logger, message.ErasureId, removed.Count, held.Count - removed.Count);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Erasure {Erasure} removed {Removed} certificates and retained {Retained}.")]
    private static partial void CertificatesErased(
        ILogger logger,
        Guid erasure,
        int removed,
        int retained);
}

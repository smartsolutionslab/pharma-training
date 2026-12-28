using SmartSolutionsLab.PharmaTraining.Modules.Certification.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Memberships;
using SmartSolutionsLab.PharmaTraining.Modules.Certification.Domain.Retention;

namespace SmartSolutionsLab.PharmaTraining.Modules.Certification.Tests.Retention;

/// <summary>The pharmacies' retention periods in memory: a set replaces the pharmacy's period at once, as the upsert does.</summary>
internal sealed class InMemoryPharmacyRetentionStore : IPharmacyRetentionStore
{
    public Dictionary<PharmacyIdentifier, PharmacyRetention> Stored { get; } = [];

    public Task<PharmacyRetention?> FindAsync(
        PharmacyIdentifier pharmacy,
        CancellationToken cancellationToken) =>
        Task.FromResult(Stored.GetValueOrDefault(pharmacy));

    public Task SetAsync(
        PharmacyRetention retention,
        CancellationToken cancellationToken)
    {
        Stored[retention.Id] = retention;
        return Task.CompletedTask;
    }

    /// <summary>Stores that the pharmacy keeps certificates for so many years.</summary>
    public void Keep(
        PharmacyIdentifier pharmacy,
        int years) =>
        Stored[pharmacy] = PharmacyRetention.Chosen(pharmacy, RetentionPeriod.From(years));
}

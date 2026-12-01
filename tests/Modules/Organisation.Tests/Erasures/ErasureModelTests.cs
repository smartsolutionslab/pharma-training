using Microsoft.EntityFrameworkCore;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>
/// The erasure log's model, without a database (#514): the pending person is a nullable column, at most one erasure is
/// pending per person (the unique index the race between two requests relies on), and an actor's erasures are indexed
/// by when they were requested, for the burst count every new erasure runs.
/// </summary>
public sealed class ErasureModelTests : IDisposable
{
    private readonly OrganisationDbContext context = new OrganisationDbContextFactory().CreateDbContext([]);

    [Fact]
    public void The_pending_person_is_a_nullable_person_id_column()
    {
        var person = Erasures().FindProperty(nameof(Erasure.Person));
        person.ShouldNotBeNull("Erasure.Person is not mapped");

        person.GetColumnName().ShouldBe("person_id");
        person.IsNullable.ShouldBeTrue("a handled erasure holds no person");
    }

    [Fact]
    public void At_most_one_erasure_is_pending_per_person()
    {
        var index = Erasures().GetIndexes()
            .SingleOrDefault(candidate => candidate.Properties.Select(property => property.Name).SequenceEqual([nameof(Erasure.Person)]));
        index.ShouldNotBeNull("no index on erasures.person_id");

        index.IsUnique.ShouldBeTrue();
        index.GetFilter().ShouldBe("person_id IS NOT NULL");
    }

    [Fact]
    public void An_actors_erasures_are_indexed_by_when_they_were_requested()
    {
        Erasures().GetIndexes()
            .Select(index => string.Join(", ", index.Properties.Select(property => property.Name)))
            .ShouldContain($"{nameof(Erasure.RequestedBy)}, {nameof(Erasure.RequestedAt)}");
    }

    public void Dispose() => context.Dispose();

    private Microsoft.EntityFrameworkCore.Metadata.IEntityType Erasures() =>
        context.Model.FindEntityType(typeof(Erasure)).ShouldNotBeNull("Erasure is not mapped");
}

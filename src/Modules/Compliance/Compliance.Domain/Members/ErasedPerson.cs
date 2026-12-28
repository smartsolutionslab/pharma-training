using SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Assignments;

namespace SmartSolutionsLab.PharmaTraining.Modules.Compliance.Domain.Members;

/// <summary>That a person was erased (#115), and when: a tombstone that holds no name.</summary>
public sealed class ErasedPerson
{
    private ErasedPerson(
        PersonIdentifier person,
        Timestamp erasedAt)
    {
        Person = person;
        ErasedAt = erasedAt;
    }

    public PersonIdentifier Person { get; }

    public Timestamp ErasedAt { get; }

    public static ErasedPerson Of(
        PersonIdentifier person,
        Timestamp erasedAt)
    {
        Ensure.That(person).IsNotNull();
        Ensure.That(erasedAt).IsNotNull();
        return new ErasedPerson(person, erasedAt);
    }
}

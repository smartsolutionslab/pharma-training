using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Microsoft.EntityFrameworkCore;

/// <summary>
/// An aggregate root's row version: a shadow <see cref="uint"/> property mapped to PostgreSQL's <c>xmin</c> system
/// column, which every UPDATE of the row moves on. EF Core checks it on every update and delete of the row, so a save
/// that loaded the row before another save changed it updates no row and fails with a
/// <see cref="DbUpdateConcurrencyException"/>. <c>RowVersionBump</c> updates the root whenever an entity under it
/// changes, so a change to its children alone is checked too. The Domain never sees it.
/// </summary>
public static class RowVersion
{
    /// <summary>The shadow property's name; its column is <c>xmin</c>.</summary>
    public const string PropertyName = "RowVersion";

    extension<T>(EntityTypeBuilder<T> builder)
        where T : class
    {
        /// <summary>
        /// Gives the entity a row version: call it on an aggregate root's configuration, or on an entity under it whose
        /// changes are kept to its own row (<c>ChangesOnlyItsOwnersRowVersion()</c> on its property).
        /// </summary>
        public EntityTypeBuilder<T> HasRowVersion()
        {
            Ensure.That(builder).IsNotNull();

            // Npgsql maps a uint row version to xmin (type xid). A system column: its migration adds no column.
            builder.Property<uint>(PropertyName).IsRowVersion();
            return builder;
        }
    }

    /// <summary>The annotation that keeps a change to its nearest row version (<c>ChangesOnlyItsOwnersRowVersion()</c> on a property or on owned entities).</summary>
    public const string OwnersOnlyAnnotation = "PharmaTraining:ChangesOnlyItsOwnersRowVersion";

    extension<TProperty>(PropertyBuilder<TProperty> builder)
    {
        /// <summary>
        /// Keeps changes to this property to the row version of the entity that holds it, when the entity has one: saving
        /// only this property checks and moves that entity's row, not its aggregate root's (docs/adr/0037).
        /// </summary>
        public PropertyBuilder<TProperty> ChangesOnlyItsOwnersRowVersion()
        {
            Ensure.That(builder).IsNotNull();
            builder.HasAnnotation(OwnersOnlyAnnotation, true);
            return builder;
        }
    }

    extension<TOwner, TDependent>(OwnedNavigationBuilder<TOwner, TDependent> builder)
        where TOwner : class
        where TDependent : class
    {
        /// <summary>
        /// Keeps adding, changing and removing these owned entities to the nearest row version above them: saving them checks
        /// and moves their owner's row (or the first owner up with a row version), not its aggregate root's (docs/adr/0037).
        /// </summary>
        public OwnedNavigationBuilder<TOwner, TDependent> ChangesOnlyItsOwnersRowVersion()
        {
            Ensure.That(builder).IsNotNull();
            builder.HasAnnotation(OwnersOnlyAnnotation, true);
            return builder;
        }
    }

    extension(IReadOnlyAnnotatable annotatable)
    {
        /// <summary>Whether a change to this property or entity type stops at its nearest row version.</summary>
        public bool ChangesOnlyItsOwnersRowVersion()
        {
            Ensure.That(annotatable).IsNotNull();
            return annotatable.FindAnnotation(OwnersOnlyAnnotation)?.Value is true;
        }
    }

    extension(IReadOnlyEntityType entityType)
    {
        /// <summary>Whether entities of this type carry a row version.</summary>
        public bool HasRowVersion()
        {
            Ensure.That(entityType).IsNotNull();
            return entityType.FindProperty(PropertyName) is { IsConcurrencyToken: true };
        }
    }
}

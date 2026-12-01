using SmartSolutionsLab.PharmaTraining.Modules.Catalog.Domain.CourseVersions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSolutionsLab.PharmaTraining.Modules.Catalog.Infrastructure.Persistence.Configurations;

public sealed class CourseVersionThumbnailConfiguration : IEntityTypeConfiguration<CourseVersionThumbnail>
{
    private const int TypeLength = 16;

    public void Configure(EntityTypeBuilder<CourseVersionThumbnail> builder)
    {
        Ensure.That(builder).IsNotNull();

        // No foreign key to the version: the thumbnail may be released before the version arrives.
        builder.ToTable("course_version_thumbnails");
        builder.HasKey(thumbnail => thumbnail.CourseVersionId).HasName("pk_course_version_thumbnails");
        builder.Property(thumbnail => thumbnail.CourseVersionId).HasColumnName("course_version_id").ValueGeneratedNever();
        builder.Property(thumbnail => thumbnail.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(TypeLength).IsRequired();
    }
}

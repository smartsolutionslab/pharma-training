using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.Persistence.Configurations;

/// <summary>
/// One row per stored event Assessment announced (#277), for the sweeps of a release before #732, which announce every event
/// without one; its primary key lets one of the submit and such a sweep commit the announcement of an event.
/// </summary>
public sealed class AnnouncedEventConfiguration : IEntityTypeConfiguration<AnnouncedEvent>
{
    public void Configure(EntityTypeBuilder<AnnouncedEvent> builder)
    {
        Ensure.That(builder).IsNotNull();

        builder.ToTable("announced_events");
        builder.HasKey(announced => new { announced.StreamId, announced.StreamVersion }).HasName(AnnouncedEventMarker.PrimaryKey);
        builder.Property(announced => announced.StreamId).HasColumnName("stream_id").ValueGeneratedNever();
        builder.Property(announced => announced.StreamVersion).HasColumnName("stream_version").ValueGeneratedNever();
        builder.Property(announced => announced.AnnouncedAt).HasColumnName("announced_at").IsRequired();
    }
}

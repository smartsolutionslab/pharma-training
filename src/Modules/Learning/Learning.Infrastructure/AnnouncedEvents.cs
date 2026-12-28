using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure;

/// <summary>
/// The markers of the stored events Learning announced (#277), in their own table; the module's unit of work commits
/// what is added in the transaction of its events and announcements.
/// </summary>
public sealed class AnnouncedEvents([FromKeyedServices(typeof(ILearningEventStore))] MartenStagedEvents staged) : IAnnouncedEvents
{
    public void Add(AnnouncedEvent announced)
    {
        Ensure.That(announced).IsNotNull();

        staged.StageAnnounced(
            LearningDbContext.Schema,
            announced.StreamId.Value,
            announced.StreamVersion.Value,
            announced.AnnouncedAt.Value);
    }
}

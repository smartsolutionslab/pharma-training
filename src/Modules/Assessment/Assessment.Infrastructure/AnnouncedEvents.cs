using Microsoft.Extensions.DependencyInjection;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.Persistence;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure;

/// <summary>
/// The markers of the stored events Assessment announced (#277), in their own table, for the sweeps of a release before
/// #732; the module's unit of work commits what is added in the transaction of its events and announcements.
/// </summary>
public sealed class AnnouncedEvents([FromKeyedServices(typeof(IAssessmentEventStore))] MartenStagedEvents staged) : IAnnouncedEvents
{
    public void Add(AnnouncedEvent announced)
    {
        Ensure.That(announced).IsNotNull();

        staged.StageAnnounced(
            AssessmentDbContext.Schema,
            announced.StreamId,
            announced.StreamVersion,
            announced.AnnouncedAt);
    }
}

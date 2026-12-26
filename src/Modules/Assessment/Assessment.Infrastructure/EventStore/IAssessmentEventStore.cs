using Marten;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Infrastructure.EventStore;

/// <summary>The Assessment module's own Marten store, registered as one of the host's stores under this type.</summary>
public interface IAssessmentEventStore : IDocumentStore;

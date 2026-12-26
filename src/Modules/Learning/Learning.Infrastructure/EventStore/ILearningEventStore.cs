using Marten;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

/// <summary>The Learning module's own Marten store, registered as one of the host's stores under this type.</summary>
public interface ILearningEventStore : IDocumentStore;

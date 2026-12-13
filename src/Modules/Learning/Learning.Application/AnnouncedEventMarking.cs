using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;

/// <summary>How Learning's announcement sweep of session starts (#679) marks a stored event it settles.</summary>
public static class AnnouncedEventMarking
{
    extension(IAnnouncedEvents announced)
    {
        /// <summary>Adds the marker of <paramref name="stored"/>, keyed on the stream it is stored in and its version there.</summary>
        public void Mark(
            UnannouncedEvent stored,
            DateTimeOffset announcedAt)
        {
            Ensure.That(announced).IsNotNull();
            Ensure.That(stored).IsNotNull();

            announced.Add(new AnnouncedEvent { StreamId = stored.StreamId, StreamVersion = stored.StreamVersion, AnnouncedAt = announcedAt });
        }
    }
}

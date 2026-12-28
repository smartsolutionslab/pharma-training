using System.Text;
using JasperFx;
using Marten;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventSourcing;
using SmartSolutionsLab.PharmaTraining.BuildingBlocks.EventStore;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application.ReadModels;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions.Events;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Infrastructure.EventStore;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.LearningSessions;

/// <summary>
/// The JSON a session's events and its view are stored in, read and written by Marten's own serializer, configured by
/// ModuleEventStore.Configure exactly as the host configures it. Stored rows are never rewritten, so each form here must
/// be read, and written again to the letter.
/// </summary>
public class StoredSessionFormTests
{
    private const string Session = "019ab0c4-0001-7d21-9c4b-2e5f8a1d3b70";
    private const string Learner = "019ab0c4-0002-7d21-9c4b-2e5f8a1d3b70";
    private const string Course = "019ab0c4-0003-7d21-9c4b-2e5f8a1d3b70";
    private const string Version = "019ab0c4-0004-7d21-9c4b-2e5f8a1d3b70";
    private const string Text = "019ab0c4-0005-7d21-9c4b-2e5f8a1d3b70";
    private const string Pdf = "019ab0c4-0006-7d21-9c4b-2e5f8a1d3b70";
    private const string Film = "019ab0c4-0007-7d21-9c4b-2e5f8a1d3b70";
    private const string At = "2027-03-01T09:00:00+00:00";

    private const string View =
        $$"""{"Id":"{{Session}}","LearnerId":"{{Learner}}","CourseId":"{{Course}}","CourseVersionId":"{{Version}}","Status":1,"StartedAt":"{{At}}","Chapters":[{"ChapterId":"{{Text}}","Kind":0,"ProgressPercent":100,"Completed":true},{"ChapterId":"{{Film}}","Kind":2,"ProgressPercent":40,"Completed":false}]}""";

    /// <summary>What a stream older than the projection leaves once a later event reached it: a view that never saw the start.</summary>
    private const string BlankView =
        $$"""{"Id":"{{Session}}","LearnerId":"00000000-0000-0000-0000-000000000000","CourseId":"00000000-0000-0000-0000-000000000000","CourseVersionId":"00000000-0000-0000-0000-000000000000","Status":2,"StartedAt":"0001-01-01T00:00:00+00:00","Chapters":[]}""";

    private static readonly ISerializer Serializer = EventStoreSerializer();

    [Theory]
    [InlineData(View)]
    [InlineData(BlankView)]
    public void A_stored_view_is_read_and_written_in_the_form_it_is_stored_in(string stored) =>
        Serializer.ToJson(Read<LearningSessionView>(stored)).ShouldBe(stored);

    [Fact]
    public void A_stored_view_is_read_with_everything_it_holds()
    {
        var view = Read<LearningSessionView>(View);

        view.Id.ShouldBe(Guid.Parse(Session));
        view.LearnerId.ShouldBe(Guid.Parse(Learner));
        view.CourseId.ShouldBe(Guid.Parse(Course));
        view.CourseVersionId.ShouldBe(Guid.Parse(Version));
        view.Status.ShouldBe(SessionStatus.ContentCompleted);
        view.StartedAt.ShouldBe(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero));
        view.Chapters.Select(chapter => (chapter.ChapterId, chapter.Kind, chapter.ProgressPercent, chapter.Completed)).ShouldBe(
        [
            (Guid.Parse(Text), ChapterKind.Text, 100, true),
            (Guid.Parse(Film), ChapterKind.Video, 40, false),
        ]);
    }

    [Theory]
    [InlineData(
        typeof(SessionStarted),
        $$"""{"Session":"{{Session}}","Learner":"{{Learner}}","Course":"{{Course}}","CourseVersion":"{{Version}}","TextChapters":["{{Text}}"],"PdfChapters":["{{Pdf}}"],"VideoChapters":["{{Film}}"],"StartedAt":"{{At}}"}""")]
    [InlineData(
        typeof(ChapterProgressRecorded),
        $$"""{"Session":"{{Session}}","Chapter":"{{Film}}","Progress":40,"RecordedAt":"{{At}}"}""")]
    [InlineData(
        typeof(ChapterCompleted),
        $$"""{"Session":"{{Session}}","Chapter":"{{Text}}","CompletedAt":"{{At}}"}""")]
    [InlineData(
        typeof(ContentCompleted),
        $$"""{"Session":"{{Session}}","Learner":"{{Learner}}","Course":"{{Course}}","CourseVersion":"{{Version}}","CompletedAt":"{{At}}"}""")]
    [InlineData(
        typeof(ChaptersReopened),
        $$"""{"Session":"{{Session}}","Chapters":["{{Text}}","{{Film}}"],"ReopenedAt":"{{At}}"}""")]
    [InlineData(
        typeof(ExhaustionNoted),
        $$"""{"Session":"{{Session}}","Notice":"{{Pdf}}","NotedAt":"{{At}}"}""")]
    [InlineData(
        typeof(SessionFinished),
        $$"""{"Session":"{{Session}}","FinishedAt":"{{At}}"}""")]
    public void A_stored_event_is_read_and_written_in_the_form_it_is_stored_in(
        Type type,
        string stored)
    {
        var read = Serializer.FromJson(type, new MemoryStream(Encoding.UTF8.GetBytes(stored)));

        read.ShouldBeAssignableTo<IDomainEvent>().ShouldBeOfType(type);
        Serializer.ToJson(read).ShouldBe(stored);
    }

    private static T Read<T>(string stored) => Serializer.FromJson<T>(new MemoryStream(Encoding.UTF8.GetBytes(stored)));

    /// <summary>Marten's serializer as the host's store has it; nothing connects to the database.</summary>
    private static ISerializer EventStoreSerializer()
    {
        var store = ModuleEventStore.Of(typeof(LearningAggregateStore).Assembly).ShouldNotBeNull();
        var options = new StoreOptions();
        store.Configure(options, "Host=localhost;Database=unused", AutoCreate.None);
        return options.Serializer();
    }
}

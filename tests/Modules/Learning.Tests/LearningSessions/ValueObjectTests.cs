using SmartSolutionsLab.PharmaTraining.Modules.Learning.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Learning.Domain.LearningSessions;

namespace SmartSolutionsLab.PharmaTraining.Modules.Learning.Tests.LearningSessions;

public class ValueObjectTests
{
    [Theory]
    [InlineData(nameof(LearningSessionIdentifier))]
    [InlineData(nameof(PersonIdentifier))]
    [InlineData(nameof(CourseIdentifier))]
    [InlineData(nameof(CourseVersionIdentifier))]
    [InlineData(nameof(ChapterIdentifier))]
    public void Every_identity_refuses_the_empty_guid(string identity) =>
        Should.Throw<GuardException>(FromEmpty(identity));

    [Fact]
    public void An_exhaustion_notice_is_never_empty() =>
        Should.Throw<GuardException>(() => ExhaustionNotice.From(Guid.Empty));

    [Fact]
    public void An_exhaustion_notice_keeps_the_identifier_it_was_made_from()
    {
        var identifier = Guid.CreateVersion7();

        ExhaustionNotice.From(identifier).Value.ShouldBe(identifier);
        ExhaustionNotice.From(identifier).ShouldBe(ExhaustionNotice.From(identifier));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void Progress_outside_0_to_100_is_refused(int value) =>
        Should.Throw<GuardException>(() => ProgressPercent.From(value));

    [Fact]
    public void Progress_compares_by_its_value()
    {
        (ProgressPercent.From(60) > ProgressPercent.From(40)).ShouldBeTrue();
        (ProgressPercent.From(60) <= ProgressPercent.From(60)).ShouldBeTrue();
        ProgressPercent.None.Value.ShouldBe(0);
    }

    [Fact]
    public void Two_spellings_of_one_instant_are_the_same_timestamp() =>
        Timestamp.From(new DateTimeOffset(2027, 3, 1, 11, 0, 0, TimeSpan.FromHours(2)))
            .ShouldBe(Timestamp.From(new DateTimeOffset(2027, 3, 1, 9, 0, 0, TimeSpan.Zero)));

    [Fact]
    public void A_video_counts_from_95_and_text_and_pdf_from_100()
    {
        CompletionRule.ThresholdFor(ChapterKind.Video).ShouldBe(ProgressPercent.From(95));
        CompletionRule.ThresholdFor(ChapterKind.Text).ShouldBe(ProgressPercent.Complete);
        CompletionRule.ThresholdFor(ChapterKind.Pdf).ShouldBe(ProgressPercent.Complete);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(420)]
    [InlineData(14_400)]
    public void A_video_duration_holds_whole_seconds_from_1_to_4_hours(int seconds) =>
        VideoDuration.From(seconds).Value.ShouldBe(seconds);

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(14_401)]
    public void A_video_duration_outside_1_second_to_4_hours_is_refused(int seconds) =>
        Should.Throw<GuardException>(() => VideoDuration.From(seconds));

    [Fact]
    public void Two_durations_of_the_same_seconds_are_equal() =>
        VideoDuration.From(420).ShouldBe(VideoDuration.From(420));

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Version_numbers_chapter_positions_and_stream_versions_count_from_1(int value)
    {
        Should.Throw<GuardException>(() => CourseVersionNumber.From(value));
        Should.Throw<GuardException>(() => ChapterPosition.From(value));
        Should.Throw<GuardException>(() => StreamVersion.From(value));
        CourseVersionNumber.From(1).Value.ShouldBe(1);
        ChapterPosition.From(1).Value.ShouldBe(1);
        StreamVersion.From(1).Value.ShouldBe(1);
    }

    /// <summary>A sweep reads on from 0, before the first event, and reads at least one event a page.</summary>
    [Fact]
    public void An_event_sequence_starts_at_0_and_an_event_limit_at_1()
    {
        EventSequence.From(0).Value.ShouldBe(0);
        EventLimit.From(1).Value.ShouldBe(1);
        Should.Throw<GuardException>(() => EventSequence.From(-1));
        Should.Throw<GuardException>(() => EventLimit.From(0));
    }

    private static Action FromEmpty(string identity) =>
        identity switch
        {
            nameof(LearningSessionIdentifier) => () => LearningSessionIdentifier.From(Guid.Empty),
            nameof(PersonIdentifier) => () => PersonIdentifier.From(Guid.Empty),
            nameof(CourseIdentifier) => () => CourseIdentifier.From(Guid.Empty),
            nameof(CourseVersionIdentifier) => () => CourseVersionIdentifier.From(Guid.Empty),
            nameof(ChapterIdentifier) => () => ChapterIdentifier.From(Guid.Empty),
            _ => throw new InvalidOperationException($"{identity} is no identity of the session."),
        };
}

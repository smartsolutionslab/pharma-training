namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

/// <summary>The old API kept for moved code; removed with <see cref="Option{T}"/>.</summary>
public class AbsenceTransitionTests
{
    private static readonly Option<string> Number = Option<string>.Some("INV-1");
    private static readonly Option<string> Nothing = Option<string>.None;

    [Fact]
    public void An_option_has_its_value_or_none()
    {
        Number.HasValue.ShouldBeTrue();
        Number.Value.ShouldBe("INV-1");
        Nothing.HasValue.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Nothing.Value);
        Number.Match(number => number.Length, () => 0).ShouldBe(5);
        Nothing.Match(number => number.Length, () => 0).ShouldBe(0);
        Number.Map(number => number.Length).ShouldBe(Option<int>.Some(5));
        Nothing.Map(number => number.Length).ShouldBe(Option<int>.None);
        Nothing.GetOrDefault("INV-0").ShouldBe("INV-0");
    }

    [Fact]
    public void A_nullable_reference_converts_into_an_option()
    {
        Option<string> found = Find(any: true);
        Option<string> missing = Find(any: false);

        found.ShouldBe(Number);
        missing.ShouldBe(Nothing);
    }

    [Fact]
    public void A_nullable_reference_answers_what_an_option_did()
    {
        Find(any: true).HasValue.ShouldBeTrue();
        Find(any: true).Value.ShouldBe("INV-1");
        Find(any: false).HasValue.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => Find(any: false).Value);
    }

    [Fact]
    public void A_nullable_reference_is_matched_mapped_and_replaced_as_an_option_was()
    {
        Find(any: true).Match(number => number.Length, () => 0).ShouldBe(5);
        Find(any: false).Match(number => number.Length, () => 0).ShouldBe(0);
        Find(any: true).Map(number => number.Length).ShouldBe(Option<int>.Some(5));
        Find(any: false).Map(number => number.Length).ShouldBe(Option<int>.None);
        Find(any: true).GetOrDefault("INV-0").ShouldBe("INV-1");
        Find(any: false).GetOrDefault("INV-0").ShouldBe("INV-0");
    }

    private static string? Find(bool any) => any ? "INV-1" : null;
}

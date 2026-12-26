using SmartSolutionsLab.PharmaTraining.Modules.Editorial.Application.PdfText;

namespace SmartSolutionsLab.PharmaTraining.Modules.Editorial.Tests.PdfExtraction;

/// <summary>The one check the AI test draft and the AI content review share for what a PDF excerpt sends (#680).</summary>
public sealed class PdfExcerptTests
{
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("\n\n")]
    [InlineData("\t \r\n")]
    [InlineData("  ")]
    public void An_empty_or_whitespace_only_excerpt_is_blank(string excerpt) =>
        PdfExcerpt.IsBlank(excerpt).ShouldBeTrue();

    [Theory]
    [InlineData("a")]
    [InlineData("\n\nApotheke")]
    public void An_excerpt_with_any_other_character_is_not_blank(string excerpt) =>
        PdfExcerpt.IsBlank(excerpt).ShouldBeFalse();

    [Theory]
    [InlineData("Apotheke", 3, "Apo")]
    [InlineData("Apotheke", 8, "Apotheke")]
    [InlineData("Apotheke", 20, "Apotheke")]
    [InlineData("Apotheke", 0, "")]
    public void A_cut_keeps_the_text_up_to_the_length(
        string text,
        int length,
        string expected) =>
        PdfExcerpt.Cut(text, length).ShouldBe(expected);

    [Fact]
    public void A_cut_never_ends_in_the_first_half_of_a_surrogate_pair() =>
        PdfExcerpt.Cut("a\U0001F48Ab", 2).ShouldBe("a");

    [Fact]
    public void A_negative_length_is_refused() =>
        Should.Throw<GuardException>(() => PdfExcerpt.Cut("Apotheke", -1));
}

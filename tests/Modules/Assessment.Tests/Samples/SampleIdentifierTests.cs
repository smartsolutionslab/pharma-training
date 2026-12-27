using SmartSolutionsLab.PharmaTraining.Modules.Assessment.Domain.Samples;

namespace SmartSolutionsLab.PharmaTraining.Modules.Assessment.Tests.Samples;

public class SampleIdentifierTests
{
    [Fact]
    public void A_new_identifier_is_a_version_7_guid() =>
        SampleIdentifier.New().Value.Version.ShouldBe(7);

    [Fact]
    public void An_identifier_comes_back_from_its_value()
    {
        var identifier = SampleIdentifier.New();

        SampleIdentifier.From(identifier.Value).ShouldBe(identifier);
        identifier.ToString().ShouldBe(identifier.Value.ToString());
    }

    [Fact]
    public void An_empty_guid_is_not_an_identifier() =>
        Should.Throw<GuardException>(() => SampleIdentifier.From(Guid.Empty));

    [Fact]
    public void A_callers_text_of_a_guid_becomes_an_identifier()
    {
        var identifier = SampleIdentifier.New();

        SampleIdentifier.TryParse(identifier.ToString(), null, out var parsed).ShouldBeTrue();
        parsed.ShouldBe(identifier);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void A_callers_malformed_or_empty_guid_is_no_identifier_and_no_exception(string? value)
    {
        SampleIdentifier.TryParse(value, null, out var parsed).ShouldBeFalse();
        parsed.ShouldBeNull();
    }
}

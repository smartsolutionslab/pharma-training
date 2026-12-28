namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

public class ValueParsingTests
{
    [Fact]
    public void Text_of_a_value_the_factory_takes_becomes_the_value_object()
    {
        Reference.TryParse("42", null, out var reference).ShouldBeTrue();
        reference!.Value.ShouldBe(42);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("forty-two")]
    [InlineData("0")]
    [InlineData("100")]
    public void Text_that_is_no_value_or_one_the_factory_refuses_becomes_none(string? text)
    {
        Reference.TryParse(text, null, out var reference).ShouldBeFalse();
        reference.ShouldBeNull();
    }
}

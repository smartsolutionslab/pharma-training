using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class ExtensionMembersAreDeclaredInExtensionBlocksTests
{
    [Fact]
    public void A_static_method_with_a_this_parameter_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class InvoiceMappings
            {
                public static string ToLabel(this Invoice invoice, string prefix) => prefix + invoice.Number;
            }
            """;

        var violation = ExtensionMembersAreDeclaredInExtensionBlocks.Violations(
            "src/Probe/InvoiceMappings.cs",
            source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/InvoiceMappings.cs:5");
        violation.ShouldContain("ToLabel");
        violation.ShouldContain("extension(Invoice invoice)");
    }

    [Fact]
    public void A_member_of_an_extension_block_passes_the_rule()
    {
        const string source = """
            namespace Probe;

            public static class InvoiceMappings
            {
                extension(Invoice invoice)
                {
                    public string ToLabel(string prefix) => prefix + invoice.Number;

                    public bool IsLarge => invoice.Total > 1000;
                }
            }
            """;

        ExtensionMembersAreDeclaredInExtensionBlocks.Violations("src/Probe/InvoiceMappings.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void A_this_in_a_body_or_a_constructor_chain_is_not_an_extension()
    {
        const string source = """
            namespace Probe;

            public sealed class Gate
            {
                private readonly int capacity;

                public Gate() : this(1) { }

                public Gate(int capacity) => this.capacity = capacity;
            }
            """;

        ExtensionMembersAreDeclaredInExtensionBlocks.Violations("src/Probe/Gate.cs", source).ShouldBeEmpty();
    }
}

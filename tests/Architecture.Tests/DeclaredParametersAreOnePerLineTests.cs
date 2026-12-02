using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class DeclaredParametersAreOnePerLineTests
{
    [Theory]
    [InlineData("public sealed record InvoiceDto(Guid Id, string Number);")]
    [InlineData("public sealed class InvoiceHandler(IInvoices invoices, TimeProvider time) { }")]
    [InlineData("public static class Math { public static int Add(int left, int right) => left + right; }")]
    [InlineData("public sealed class Gate { public Gate(int capacity, int queue) { } }")]
    [InlineData("public delegate void Changed(object sender, string name);")]
    [InlineData("public sealed class Grid { public int this[int row, int column] => row * column; }")]
    [InlineData("public static class Local { public static int Run() { return Add(1, 2); static int Add(int left, int right) => left + right; } }")]
    [InlineData("public sealed record Money(decimal Amount, string Currency) { public static Money operator +(Money left, Money right) => left; }")]
    public void Two_parameters_on_one_line_fail_the_rule(string declaration)
    {
        var source = $"namespace Probe;\n\n{declaration}\n";

        DeclaredParametersAreOnePerLine.Violations("src/Probe/Probe.cs", source).ShouldNotBeEmpty();
    }

    [Fact]
    public void A_list_whose_first_parameter_shares_the_opening_line_fails_the_rule()
    {
        const string source = """
            namespace Probe;

            public sealed record InvoiceDto(Guid Id,
                string Number);
            """;

        var violation = DeclaredParametersAreOnePerLine.Violations(
            "src/Probe/InvoiceDto.cs",
            source).ShouldHaveSingleItem();

        violation.ShouldContain("src/Probe/InvoiceDto.cs:3");
        violation.ShouldContain("InvoiceDto");
    }

    [Fact]
    public void Each_parameter_on_a_line_of_its_own_passes_the_rule()
    {
        const string source = """
            namespace Probe;

            public sealed record InvoiceDto(
                Guid Id,
                string Number) : IDto;

            public sealed class InvoiceHandler(
                IInvoices invoices,
                TimeProvider time)
            {
                public Task<Result<Unit, ApiError>> HandleAsync(
                    PayInvoice command,
                    CancellationToken cancellationToken) => Task.FromResult(Unit.Value);
            }
            """;

        DeclaredParametersAreOnePerLine.Violations("src/Probe/InvoiceDto.cs", source).ShouldBeEmpty();
    }

    [Fact]
    public void One_parameter_and_a_lambdas_parameters_stay_on_their_line()
    {
        const string source = """
            namespace Probe;

            public sealed record InvoiceId(Guid Value);

            public static class Endpoints
            {
                public static void Map(IEndpointRouteBuilder endpoints) =>
                    endpoints.MapGet("/invoices", (Page? page, PageSize? pageSize) => Results.Ok());
            }
            """;

        DeclaredParametersAreOnePerLine.Violations("src/Probe/InvoiceId.cs", source).ShouldBeEmpty();
    }
}

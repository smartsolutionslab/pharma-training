using System.Globalization;
using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

public class ResultTests
{
    private static readonly ApiError NotFound = new InvoiceNotFound();

    [Fact]
    public void A_value_converts_into_a_result_that_holds_it()
    {
        Result<int> result = 42;

        result.Value.ShouldBeOfType<int>().ShouldBe(42);
    }

    [Fact]
    public void An_error_converts_into_a_result_that_holds_it()
    {
        Result<int> result = NotFound;

        result.Value.ShouldBeOfType<InvoiceNotFound>().ShouldBe(NotFound);
    }

    [Fact]
    public void A_switch_takes_the_case_the_result_holds()
    {
        Describe(42).ShouldBe("42");
        Describe(NotFound).ShouldBe("billing.invoice-not-found");
    }

    [Fact]
    public void An_error_passes_on_into_another_result_type()
    {
        Length(NotFound).Value.ShouldBeOfType<InvoiceNotFound>().ShouldBe(NotFound);
        Length("INV-12").Value.ShouldBeOfType<int>().ShouldBe(6);
    }

    [Fact]
    public void A_domain_result_holds_its_value_or_its_domain_error()
    {
        Result<Unit, DomainError> paid = Unit.Value;
        Result<Unit, DomainError> overdue = new InvoiceOverdue();

        (paid is Unit).ShouldBeTrue();
        (paid is DomainError).ShouldBeFalse();
        (overdue is InvoiceOverdue { Code: "billing.invoice-overdue" }).ShouldBeTrue();
    }

    [Fact]
    public void A_domain_error_becomes_an_api_error_with_the_status_application_gives_it()
    {
        var overdue = new InvoiceOverdue();

        var error = ApiError.From(overdue, HttpStatusCode.Conflict);

        error.Code.ShouldBe("billing.invoice-overdue");
        error.Message.ShouldBe("The invoice is overdue.");
        error.Status.ShouldBe(HttpStatusCode.Conflict);
        error.ShouldBeOfType<DomainFailure>().Error.ShouldBe(overdue);
        Unit.Value.ShouldBe(default(Unit));
    }

    private static string Describe(Result<int> result) =>
        result switch
        {
            int value => value.ToString(CultureInfo.InvariantCulture),
            ApiError error => error.Code,
        };

    private static Result<int> Length(Result<string> number) =>
        number switch
        {
            string value => value.Length,
            ApiError error => error,
        };

    private sealed record InvoiceNotFound() : ApiError(
        "billing.invoice-not-found",
        "No such invoice.",
        HttpStatusCode.NotFound);

    private sealed record InvoiceOverdue() : DomainError("billing.invoice-overdue", "The invoice is overdue.");
}

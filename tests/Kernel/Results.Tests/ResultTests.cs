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

    [Fact]
    public void A_result_nobody_set_is_refused_wherever_it_is_matched()
    {
        var unset = Unset<Result<int>>();

        IsRefused(() => unset is ApiError);
        IsRefused(() => unset is not ApiError);
        IsRefused(() => unset is InvoiceNotFound);
        IsRefused(() => unset is int);
        IsRefused(() => Describe(unset));
    }

    [Fact]
    public void A_unit_result_nobody_set_is_no_success()
    {
        var unset = Unset<Result<Unit>>();

        IsRefused(() => unset is ApiError);
        IsRefused(() => unset is Unit);
    }

    [Fact]
    public void A_result_nobody_set_is_refused_whatever_its_value_is()
    {
        var text = Unset<Result<string>>();
        var formattable = Unset<Result<IFormattable>>();
        var anything = Unset<Result<object>>();

        IsRefused(() => text is ApiError);
        IsRefused(() => formattable is ApiError);
        IsRefused(() => anything is ApiError);
    }

    [Fact]
    public void A_domain_result_nobody_set_is_refused_wherever_it_is_matched()
    {
        var unset = Unset<Result<Unit, DomainError>>();

        IsRefused(() => unset is DomainError);
        IsRefused(() => unset is InvoiceOverdue);
        IsRefused(() => unset is Unit);
        IsRefused(() => Describe(unset));
    }

    [Fact]
    public async Task An_awaited_result_nobody_set_is_no_success()
    {
        var unset = await Task.FromResult(Unset<Result<Unit>>());

        IsRefused(() => unset is ApiError);
    }

    [Fact]
    public void Only_a_result_nobody_set_is_null()
    {
        Result<int> value = 42;
        Result<int> error = NotFound;

        (Unset<Result<int>>() is null).ShouldBeTrue();
        (value is null).ShouldBeFalse();
        (error is null).ShouldBeFalse();
        (Unset<Result<Unit, DomainError>>() is null).ShouldBeTrue();
    }

    [Fact]
    public void A_result_made_from_null_is_a_result_nobody_set()
    {
        string? nothing = null;
        Result<string> made = nothing!;
        Result<string, DomainError> domain = nothing!;

        IsRefused(() => made is ApiError);
        IsRefused(() => domain is DomainError);
    }

    [Fact]
    public void A_value_known_by_an_interface_or_as_an_object_is_matched_beside_the_error()
    {
        IFormattable number = 42;
        var formattable = Of(number);
        Result<IFormattable> refused = NotFound;
        Result<object> anything = "INV-12";
        Result<object> missing = NotFound;

        (formattable is IFormattable).ShouldBeTrue();
        (formattable is ApiError).ShouldBeFalse();
        (refused is InvoiceNotFound).ShouldBeTrue();
        (anything is string).ShouldBeTrue();
        (anything is ApiError).ShouldBeFalse();
        (missing is ApiError { Code: "billing.invoice-not-found" }).ShouldBeTrue();
    }

    /// <summary>Asks the message too: the exception of a switch no arm matches derives from this one.</summary>
    private static void IsRefused(Func<object?> question)
    {
        var refusal = Should.Throw<InvalidOperationException>(question);

        refusal.Message.ShouldBe("The result was never set: it holds neither a value nor an error.");
    }

    private static TResult Unset<TResult>()
        where TResult : struct => default;

    private static Result<TValue> Of<TValue>(TValue value)
        where TValue : notnull => value;

    private static string Describe(Result<Unit, DomainError> result) =>
        result switch
        {
            Unit => "paid",
            DomainError error => error.Code,
        };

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

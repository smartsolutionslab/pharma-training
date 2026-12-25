using System.Net;

namespace SmartSolutionsLab.PharmaTraining.Kernel.Tests;

/// <summary>The old API kept for moved code; removed with <see cref="ResultTransition"/>.</summary>
public class ResultTransitionTests
{
    private static readonly ApiError NotFound = new InvoiceNotFound();
    private static readonly DomainError Overdue = new InvoiceOverdue();

    [Fact]
    public void Success_makes_a_result_that_holds_the_value()
    {
        Result<int> result = Success(42);
        Result<int, DomainError> domain = Success(42);

        result.Value.ShouldBeOfType<int>().ShouldBe(42);
        result.IsFailure.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => result.Error);
        domain.IsFailure.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => domain.Error);
    }

    [Fact]
    public void Failure_makes_a_result_that_holds_the_error()
    {
        Result<int> result = Failure(NotFound);
        Result<int, DomainError> domain = Failure(Overdue);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(NotFound);
        domain.IsFailure.ShouldBeTrue();
        domain.Error.ShouldBe(Overdue);
    }

    [Fact]
    public void A_domain_result_has_the_value_of_a_success_and_refuses_it_of_a_failure()
    {
        var success = Result<int, DomainError>.Success(42);
        var failure = Result<int, DomainError>.Failure(Overdue);

        success.IsSuccess.ShouldBeTrue();
        success.Value.ShouldBe(42);
        failure.IsSuccess.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => failure.Value);
    }

    [Fact]
    public void Match_takes_the_branch_of_the_case_the_result_holds()
    {
        Result<int> result = 42;
        Result<int> failed = NotFound;

        result.IsSuccess.ShouldBeTrue();
        result.Match(value => value + 1, _ => 0).ShouldBe(43);
        failed.Match(value => value + 1, _ => 0).ShouldBe(0);
        Result<int, DomainError>.Success(42).Match(value => value + 1, _ => 0).ShouldBe(43);
        Result<int, DomainError>.Failure(Overdue).Match(value => value + 1, _ => 0).ShouldBe(0);
    }

    [Fact]
    public void Map_error_translates_a_failure_and_keeps_a_success()
    {
        Result<int> result = 42;
        Result<int> failed = NotFound;

        result.MapError(error => error.Code).Value.ShouldBe(42);
        failed.MapError(error => error.Code).Error.ShouldBe("billing.invoice-not-found");
        Result<int, DomainError>.Success(42).MapError(error => error.Code).Value.ShouldBe(42);
        Result<int, DomainError>.Failure(Overdue).MapError(error => error.Code).Error.ShouldBe("billing.invoice-overdue");
    }

    private sealed record InvoiceNotFound() : ApiError(
        "billing.invoice-not-found",
        "No such invoice.",
        HttpStatusCode.NotFound);

    private sealed record InvoiceOverdue() : DomainError("billing.invoice-overdue", "The invoice is overdue.");
}

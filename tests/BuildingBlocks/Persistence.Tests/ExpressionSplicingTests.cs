using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence.Tests;

/// <summary>
/// A lambda an expression takes as a parameter is written out where the expression compiles it, so nothing is left that
/// EF Core cannot translate (#702). The printed tree is compared: it is what a query provider is handed.
/// </summary>
public class ExpressionSplicingTests
{
    [Fact]
    public void A_called_lambda_is_replaced_by_its_body_over_the_argument()
    {
        Expression<Func<string, int>> length = text => text.Length;
        Expression<Func<Uri, int>> expression = uri => length.Compile()(uri.Host) + 1;

        var spliced = expression.Splice();

        spliced.ToString().ShouldBe("uri => (uri.Host.Length + 1)");
        spliced.Compile()(new Uri("https://blob/")).ShouldBe(5);
    }

    [Fact]
    public void A_lambda_handed_to_an_operator_is_replaced_by_itself()
    {
        Expression<Func<string, int>> length = text => text.Length;
        Expression<Func<string[], IEnumerable<string>>> expression = texts => texts.OrderBy(length.Compile());

        var spliced = expression.Splice();

        spliced.ToString().ShouldBe("texts => texts.OrderBy(text => text.Length)");
        spliced.Compile()(["drei", "a", "zwo"]).ShouldBe(["a", "zwo", "drei"]);
    }

    /// <summary>As a version's DTO holds its questions' DTOs, which take the options' position.</summary>
    [Fact]
    public void A_lambda_inside_a_spliced_lambda_is_replaced_too()
    {
        Expression<Func<string, int>> length = text => text.Length;
        Expression<Func<string[], int>> sum = texts => texts.Sum(text => length.Compile()(text));
        Expression<Func<string[][], IEnumerable<int>>> expression = all => all.Select(sum.Compile());

        var spliced = expression.Splice();

        spliced.ToString().ShouldBe("all => all.Select(texts => texts.Sum(text => text.Length))");
    }

    [Fact]
    public void A_shadow_property_read_reaches_the_query_as_it_was_written()
    {
        Expression<Func<string, int>> position = text => EF.Property<int>(text, "Position");
        Expression<Func<string, int>> expression = text => position.Compile()(text);

        expression.Splice().Body.ShouldBeAssignableTo<MethodCallExpression>().ShouldNotBeNull()
            .Method.DeclaringType.ShouldBe(typeof(EF));
    }

    [Fact]
    public void An_expression_that_compiles_no_lambda_stays_as_it_is()
    {
        Func<string, int> length = text => text.Length;
        Expression<Func<string, int>> expression = text => length(text.Trim());

        expression.Splice().ToString().ShouldBe(expression.ToString());
    }

    /// <summary>Such a lambda differs per row, so no query can hold it: it fails here, not as a silent read in memory.</summary>
    [Fact]
    public void A_lambda_that_depends_on_the_querys_own_parameter_is_refused()
    {
        Expression<Func<Expression<Func<int>>, int>> expression = lambda => lambda.Compile()();

        Should.Throw<InvalidOperationException>(() => expression.Splice());
    }
}

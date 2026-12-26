using System.Linq.Expressions;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

/// <summary>
/// Lets a DTO expression of an Application project take what only Infrastructure can write (a shadow property read with
/// <c>EF.Property</c>) or another DTO expression as a parameter, without a reference to EF Core. The expression uses the
/// parameter as <c>position.Compile()(chapter)</c>, or hands <c>position.Compile()</c> to an operator such as
/// <c>OrderBy</c>; the store calls <c>Splice()</c> on it before the <c>Select</c>, since EF Core cannot translate either.
/// </summary>
public static class ExpressionSplicing
{
    extension<TDelegate>(Expression<TDelegate> expression)
        where TDelegate : Delegate
    {
        /// <summary>The expression with every compiled lambda in it written out in its place, at any depth.</summary>
        public Expression<TDelegate> Splice()
        {
            Ensure.That(expression).IsNotNull();

            var body = new CompiledLambdaSplicer().Visit(expression.Body);
            return Expression.Lambda<TDelegate>(body, expression.Parameters);
        }
    }
}

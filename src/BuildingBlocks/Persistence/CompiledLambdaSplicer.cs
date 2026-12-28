using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore.Query;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Persistence;

/// <summary>Replaces <c>lambda.Compile()</c> by the lambda, and a call of it by its body over the call's arguments.</summary>
internal sealed class CompiledLambdaSplicer : ExpressionVisitor
{
    protected override Expression VisitMethodCall(MethodCallExpression node)
    {
        if (node is { Object: { } lambda, Method.Name: nameof(LambdaExpression.Compile) }
            && lambda.Type.IsAssignableTo(typeof(LambdaExpression)))
        {
            return Visit(ValueOf(lambda));
        }

        return base.VisitMethodCall(node);
    }

    protected override Expression VisitInvocation(InvocationExpression node)
    {
        var called = Visit(node.Expression);
        var arguments = Visit(node.Arguments);
        if (called is not LambdaExpression lambda) return node.Update(called, arguments);

        return new ReplacingExpressionVisitor(lambda.Parameters, arguments).Visit(lambda.Body);
    }

    /// <summary>The lambda a captured variable or a call without the query's own parameters stands for; any other throws.</summary>
    private static LambdaExpression ValueOf(Expression lambda) =>
        Expression.Lambda<Func<LambdaExpression>>(lambda).Compile(preferInterpretation: true)();
}

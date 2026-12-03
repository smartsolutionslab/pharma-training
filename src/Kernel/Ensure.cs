using System.Runtime.CompilerServices;

namespace SmartSolutionsLab.PharmaTraining.Kernel;

/// <summary>
/// Fluent argument guards (docs/adr). The string overload also validates value-object invariants: the first failed
/// predicate throws <see cref="GuardException"/>, which a value object's factory may translate into a failure.
/// </summary>
public static class Ensure
{
    private static readonly HashSet<string> PredefinedTypes =
    [
        "bool", "byte", "sbyte", "char", "decimal", "double", "float", "int", "uint", "nint", "nuint",
        "long", "ulong", "short", "ushort", "object", "string",
    ];

    /// <summary>
    /// Begins a guard chain for a <see cref="string"/> argument; the parameter name is captured from the call site
    /// like every other overload's.
    /// </summary>
    public static EnsuredString That(
        string value,
        [CallerArgumentExpression(nameof(value))] string parameterName = "") =>
        new(value, NameOf(parameterName));

    /// <summary>
    /// Begins a guard chain for a reference-type argument; the parameter
    /// name is captured from the call site. Pair with
    /// <see cref="EnsuredObject{T}.IsNotNull"/> in place of
    /// <c>ArgumentNullException.ThrowIfNull</c>. The <c>string</c> overload
    /// above is more specific, so string arguments still flow to it.
    /// </summary>
    public static EnsuredObject<T> That<T>(
        T value,
        [CallerArgumentExpression(nameof(value))] string parameterName = "")
        where T : class =>
        new(value, NameOf(parameterName));

    /// <summary>
    /// Begins a guard chain for a <see cref="Guid"/> argument; pair with
    /// <see cref="EnsuredGuid.IsNotEmpty"/> in place of a
    /// <c>value == Guid.Empty ? throw …</c> precondition.
    /// A dedicated overload is needed because value types do not bind to
    /// the reference-type <c>That&lt;T&gt;</c> above.
    /// </summary>
    public static EnsuredGuid That(
        Guid value,
        [CallerArgumentExpression(nameof(value))] string parameterName = "") =>
        new(value, NameOf(parameterName));

    /// <summary>
    /// Begins a guard chain for an <see cref="int"/> argument; pair with
    /// <see cref="EnsuredValue{T}.AtLeast"/> / <see cref="EnsuredValue{T}.InRange"/>
    /// / <see cref="EnsuredValue{T}.Satisfies"/> in place of a numeric-range
    /// <c>throw new ArgumentException</c> precondition.
    /// </summary>
    public static EnsuredValue<int> That(
        int value,
        [CallerArgumentExpression(nameof(value))] string parameterName = "") =>
        new(value, NameOf(parameterName));

    /// <summary>
    /// Begins a guard chain for a <see cref="decimal"/> argument. A dedicated
    /// overload is needed for the same reason the <see cref="int"/> one is:
    /// value types do not bind to the reference-type <c>That&lt;T&gt;</c> above,
    /// and <see cref="EnsuredValue{T}"/> is already generic over any comparable
    /// struct.
    /// </summary>
    public static EnsuredValue<decimal> That(
        decimal value,
        [CallerArgumentExpression(nameof(value))] string parameterName = "") =>
        new(value, NameOf(parameterName));

    /// <summary>
    /// Begins a guard chain for a <see cref="DateTimeOffset"/> argument, an
    /// instant another module sent or a caller passed. A dedicated overload is
    /// needed for the same reason the <see cref="int"/> one is: value types do
    /// not bind to the reference-type <c>That&lt;T&gt;</c> above. Pair with
    /// <see cref="EnsuredValue{T}.Satisfies"/>, e.g. to refuse <c>default</c>.
    /// </summary>
    public static EnsuredValue<DateTimeOffset> That(
        DateTimeOffset value,
        [CallerArgumentExpression(nameof(value))] string parameterName = "") =>
        new(value, NameOf(parameterName));

    /// <summary>
    /// The name a guard reports for the expression the caller passed. A member of an argument
    /// (<c>message.Questions.Sha256</c>) is named by its last member, <c>Sha256</c>, as <c>nameof</c> would name it,
    /// so a call site needs no <c>nameof</c> of its own. Anything else (<c>quantity + 11</c>, <c>Guid.Empty</c>,
    /// <c>string.Empty</c>) and a name given explicitly are kept as they are.
    /// </summary>
    private static string NameOf(string expression)
    {
        var firstDot = expression.IndexOf('.', StringComparison.Ordinal);
        if (firstDot <= 0 || !IsMemberChain(expression) || !IsArgument(expression[..firstDot]))
        {
            return expression;
        }
        return expression[(expression.LastIndexOf('.') + 1)..];
    }

    private static bool IsMemberChain(string expression) =>
        expression.Split('.').All(segment => segment.Length > 0
            && (char.IsLetter(segment[0]) || segment[0] == '_')
            && segment.All(character => char.IsLetterOrDigit(character) || character == '_'));

    private static bool IsArgument(string root) =>
        (char.IsLower(root[0]) || root[0] == '_') && !PredefinedTypes.Contains(root);
}

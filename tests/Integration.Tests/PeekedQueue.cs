using System.Globalization;

namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// What a peek through a subscription or its dead-letter queue found (#590): how many messages it holds, whether the count
/// stopped at the peek's limit, and whether the awaited envelope is among them.
/// </summary>
internal sealed record PeekedQueue(
    int Messages,
    bool Capped,
    bool HoldsEnvelope)
{
    /// <summary>The count as the diagnosis says it: <c>≥5000</c> where the peek stopped at its limit.</summary>
    public override string ToString() => (Capped ? "≥" : string.Empty) + Messages.ToString(CultureInfo.InvariantCulture);
}

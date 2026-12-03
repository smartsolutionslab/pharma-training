namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>A module's subscription to one topic, peeked (#590): its active messages and its native dead letters.</summary>
internal sealed record SubscriptionCount(
    string Topic,
    PeekedQueue Active,
    PeekedQueue DeadLettered);

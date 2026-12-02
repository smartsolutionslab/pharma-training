namespace SmartSolutionsLab.PharmaTraining.Integration.Tests;

/// <summary>
/// A request through the edge to a service whose host has stopped, refused before it is sent (#580): without it the
/// request met the client's retries and failed only after a minute and more, with nothing saying why. Not an
/// <see cref="HttpRequestException"/>, so no resilience strategy retries it.
/// </summary>
public sealed class ServiceStoppedException(string message) : Exception(message);

namespace SmartSolutionsLab.PharmaTraining.Host.Messaging;

/// <summary>
/// An event from the broker that did not arrive through its own topic (<see cref="PublisherCheck"/>, docs/adr/0053), the
/// only one its publisher may send it to. Trying it again cannot change how it arrived, so it is dead-lettered without a
/// retry; replaying it fails the same way.
/// </summary>
public sealed class ForgedPublisherException : Exception
{
    public ForgedPublisherException()
    {
    }

    public ForgedPublisherException(string message)
        : base(message)
    {
    }

    public ForgedPublisherException(
        string message,
        Exception innerException)
        : base(message, innerException)
    {
    }
}

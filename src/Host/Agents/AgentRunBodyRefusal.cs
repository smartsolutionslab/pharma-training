using SmartSolutionsLab.PharmaTraining.BuildingBlocks.Agents;

namespace SmartSolutionsLab.PharmaTraining.Host.Agents;

/// <summary>
/// Answers a run whose body the server refuses as larger than the endpoint reads
/// (<see cref="AgentRunLimits.MaxBodyBytes"/>) as <see cref="AgentRunTooLarge"/>, with the problem details every other
/// refusal of a run carries (#683). Kestrel refuses such a body with a <see cref="BadHttpRequestException"/> of status
/// 413 from the read: on the first one for a declared length, before a byte is read, and on the read past the limit for
/// a body of unknown length. Any other refusal of the body (a broken chunk, status 400) is left to the host's error
/// handling.
/// </summary>
internal sealed class AgentRunBodyRefusal : IEndpointFilter
{
    public async ValueTask<object?> InvokeAsync(
        EndpointFilterInvocationContext context,
        EndpointFilterDelegate next)
    {
        Ensure.That(context).IsNotNull();
        Ensure.That(next).IsNotNull();

        try
        {
            return await next(context);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            var refusal = new AgentRunTooLarge();
            return TypedResults.Problem(
                title: refusal.Message,
                statusCode: (int)refusal.Status,
                extensions: new Dictionary<string, object?> { ["code"] = refusal.Code });
        }
    }
}

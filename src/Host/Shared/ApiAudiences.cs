namespace SmartSolutionsLab.PharmaTraining.Host;

/// <summary>
/// The audiences a host accepts in an access token, and the one policy that admits the narrower of them (#628). A user's
/// token, from the web client, carries <see cref="Api"/>, which every endpoint requires. The edge's own token, from the
/// client <c>pharma-training-edge</c>, carries <see cref="Agents"/> alone, which only <c>GET /&lt;module&gt;/agents</c>
/// admits, through <see cref="ListAgentsPolicy"/>: the edge asks it at startup, and its token reaches nothing else.
/// </summary>
public static class ApiAudiences
{
    /// <summary>The audience of a user's token, which the default policy requires.</summary>
    public const string Api = "pharma-training-api";

    /// <summary>The audience of the edge's own token, for the list of a service's agents alone.</summary>
    public const string Agents = "pharma-training-agents";

    /// <summary>The policy of <c>GET /&lt;module&gt;/agents</c>: a token of either audience.</summary>
    public const string ListAgentsPolicy = "host.list-agents";
}

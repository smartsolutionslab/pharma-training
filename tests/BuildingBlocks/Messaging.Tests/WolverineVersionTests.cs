using Microsoft.Extensions.DependencyModel;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging.Tests;

/// <summary>
/// <c>ModuleUnitOfWork.TryCommitAsync</c> runs the steps of WolverineFx.EntityFrameworkCore 6.67.0's
/// <c>DbContextOutbox&lt;T&gt;.SaveChangesAndFlushMessagesAsync</c> itself (save, commit, then flush), so that only a failure
/// before the commit is a lost race. A Wolverine update that adds a step there would be skipped silently on that path,
/// and Dependabot groups minor updates. So the version is pinned here: when this fails, read the new version's
/// <c>SaveChangesAndFlushMessagesAsync</c> and <c>EfCoreOutboxFlushing</c>, and the flush they hand over to in WolverineFx
/// itself (<c>MessageContext.FlushOutgoingMessagesAsync</c> and <c>SendAllOutgoingMessagesInlineAsync</c>, the
/// envelope's <c>StoreAndForwardAsync</c> and <c>QuickSendAsync</c>, the sending agents, the RabbitMQ sender and the
/// PostgreSQL outbox store), bring <c>TryCommitAsync</c> in line, and only then move this expectation to the new version.
/// <para>
/// 6.65.1 to 6.67.0, compared at the tags' sources (#529): <c>DbContextOutbox.cs</c> and <c>EfCoreOutboxFlushing.cs</c>
/// are identical, and so are <c>MessageBus.cs</c>, <c>Envelope.cs</c>, <c>Envelope.Internals.cs</c>,
/// <c>WolverineRuntime.cs</c>, <c>SendingAgent.cs</c>, <c>DurableSendingAgent.cs</c>, <c>InlineSendingAgent.cs</c>,
/// <c>BufferedSendingAgent.cs</c>, <c>ISendingAgent.cs</c>, <c>DurableLocalQueue.cs</c>, <c>BufferedLocalQueue.cs</c>,
/// <c>RabbitMqSender.cs</c>, <c>RabbitMqChannelAgent.cs</c>, <c>MessageDatabase.Outgoing.cs</c> and
/// <c>PostgresqlMessageStore.cs</c>. (Since #532 the transport's sender is Azure Service Bus's, not RabbitMQ's; it is reached
/// only through the durable sending agent once the outbox is committed, and was not part of that comparison: the next
/// version's check reads <c>AzureServiceBusSender</c> in place of the RabbitMQ files.) <c>MessageContext.cs</c> differs only in <c>ReScheduleAsync</c> (6.66.0): once
/// a retry is saved to the durable inbox, an inline listener's delivery is acknowledged. That is a consumer's retry,
/// not the flush after a commit, so <c>TryCommitAsync</c> needed no change; and the host's listeners all use the durable
/// inbox (<c>UseDurableInboxOnAllListeners</c>), whose receiver settles a delivery itself, so it does not apply to them.
/// </para>
/// </summary>
public class WolverineVersionTests
{
    private const string Checked = "6.67.0";

    [Fact]
    public void The_wolverine_ef_core_outbox_is_the_version_try_commit_async_was_checked_against()
    {
        // Wolverine's assemblies carry no version of their own (0.0.0.0), so the package NuGet resolved is read from the
        // test's dependency manifest (deps.json), the same one the module hosts are built with.
        var package = DependencyContext.Default.ShouldNotBeNull().RuntimeLibraries
            .Single(library => library.Name == "WolverineFx.EntityFrameworkCore");

        ShouldBeTheCheckedVersion(package.Version);
    }

    /// <summary>A prerelease of the next version (6.68.0-beta.1) fails with the same guidance as a release, not a parse error.</summary>
    [Theory]
    [InlineData("6.68.0")]
    [InlineData("6.68.0-beta.1")]
    [InlineData("6.67.0-rc.2")]
    public void Any_other_version_fails_with_the_guidance_to_recheck(string resolved)
    {
        var failed = Should.Throw<ShouldAssertException>(() => ShouldBeTheCheckedVersion(resolved));

        failed.Message.ShouldContain("recheck ModuleUnitOfWork.TryCommitAsync");
    }

    private static void ShouldBeTheCheckedVersion(string resolved) =>
        resolved.ShouldBe(
            Checked,
            "WolverineFx.EntityFrameworkCore moved: recheck ModuleUnitOfWork.TryCommitAsync against its SaveChangesAndFlushMessagesAsync before moving this version.");
}

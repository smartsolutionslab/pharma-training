using Microsoft.Extensions.DependencyModel;

namespace SmartSolutionsLab.PharmaTraining.BuildingBlocks.Messaging.Tests;

/// <summary>
/// <c>RaceAnsweringUnitOfWork.TryCommitAsync</c> runs the steps of WolverineFx.EntityFrameworkCore 7.4.4's
/// <c>DbContextOutbox&lt;T&gt;.SaveChangesAndFlushMessagesAsync</c> itself (save, commit, then flush), so that only a failure
/// before the commit is a lost race. A Wolverine update that adds a step there would be skipped silently on that path,
/// and Dependabot groups minor updates. So the version is pinned here: when this fails, read the new version's
/// <c>SaveChangesAndFlushMessagesAsync</c> and <c>EfCoreOutboxFlushing</c>, and the flush they hand over to in WolverineFx
/// itself (<c>MessageContext.FlushOutgoingMessagesAsync</c> and <c>SendAllOutgoingMessagesInlineAsync</c>, the
/// envelope's <c>StoreAndForwardAsync</c> and <c>QuickSendAsync</c>, the sending agents, the Azure Service Bus sender and the
/// PostgreSQL outbox store), bring <c>TryCommitAsync</c> in line, and only then move this expectation to the new version.
/// <para>
/// 7.2.0 to 7.4.4, compared from the source at both tags and the published assemblies: <c>DbContextOutbox</c>,
/// <c>EfCoreOutboxFlushing</c> and the Azure Service Bus senders are identical, and the message context's flush, the
/// envelope's <c>StoreAndForwardAsync</c> and <c>QuickSendAsync</c> and the PostgreSQL insert of an outgoing row are
/// unchanged. New is that the durable sending agents drop an envelope handed to them before their node was found
/// ejected, and leave its row to recovery. That needs the row saved before the flush, the order
/// <c>TryCommitAsync</c> keeps.
/// </para>
/// </summary>
public class WolverineVersionTests
{
    private const string Checked = "7.4.4";

    [Fact]
    public void The_wolverine_ef_core_outbox_is_the_version_try_commit_async_was_checked_against()
    {
        // Wolverine's assemblies carry no version of their own (0.0.0.0), so the package NuGet resolved is read from the
        // test's dependency manifest (deps.json), the same one the module hosts are built with.
        var package = DependencyContext.Default.ShouldNotBeNull().RuntimeLibraries
            .Single(library => library.Name == "WolverineFx.EntityFrameworkCore");

        ShouldBeTheCheckedVersion(package.Version);
    }

    /// <summary>A prerelease of the next version (7.3.0-beta.1) fails with the same guidance as a release, not a parse error.</summary>
    [Theory]
    [InlineData("7.3.0")]
    [InlineData("7.3.0-beta.1")]
    [InlineData("7.2.0-rc.2")]
    public void Any_other_version_fails_with_the_guidance_to_recheck(string resolved)
    {
        var failed = Should.Throw<ShouldAssertException>(() => ShouldBeTheCheckedVersion(resolved));

        failed.Message.ShouldContain("recheck RaceAnsweringUnitOfWork.TryCommitAsync");
    }

    private static void ShouldBeTheCheckedVersion(string resolved) =>
        resolved.ShouldBe(
            Checked,
            "WolverineFx.EntityFrameworkCore moved: recheck RaceAnsweringUnitOfWork.TryCommitAsync against its SaveChangesAndFlushMessagesAsync before moving this version.");
}

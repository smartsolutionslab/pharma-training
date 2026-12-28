using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Erasures;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests.Erasures;

/// <summary>The erasure log's entry: requested by support, its confirmation handled once, each module's step recorded once.</summary>
public class ErasureTests
{
    private static readonly PersonIdentifier Support = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly PersonIdentifier Person = PersonIdentifier.From(Guid.CreateVersion7());
    private static readonly Timestamp RequestedAt =
        Timestamp.From(new DateTimeOffset(2027, 5, 3, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void A_requested_erasure_is_pending_with_no_steps()
    {
        var id = ErasureIdentifier.New();

        var erasure = Erasure.Request(id, Person, Support, RequestedAt);

        erasure.Id.ShouldBe(id);
        erasure.RequestedBy.ShouldBe(Support);
        erasure.RequestedAt.ShouldBe(RequestedAt);
        erasure.Confirmation().ShouldBe(ErasureConfirmation.Pending);
        erasure.ConfirmationHandledAt().ShouldBeNull();
        erasure.Steps.ShouldBeEmpty();
    }

    /// <summary>#514: while its confirmation is pending, the erasure knows whose it is, so a second request finds it.</summary>
    [Fact]
    public void A_requested_erasure_holds_its_person_while_pending()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);

        erasure.Pending().Person.ShouldBe(Person);
    }

    /// <summary>
    /// #539, owner decision (a): handling the confirmation no longer forgets the person's id. The erasure holds it until
    /// the account's step completes, so the person cannot accept an invitation or register a pharmacy in between.
    /// </summary>
    [Theory]
    [InlineData(ErasureConfirmation.Mailed)]
    [InlineData(ErasureConfirmation.NoAddress)]
    [InlineData(ErasureConfirmation.Refused)]
    public void Handling_the_confirmation_keeps_the_person_until_the_accounts_step(ErasureConfirmation confirmation)
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);

        erasure.ConfirmationHandled(confirmation, RequestedAt.PlusDays(1));

        erasure.Pending().Person.ShouldBe(Person);
    }

    /// <summary>#539: the account's step, <c>keycloak</c>, is the one that forgets the person.</summary>
    [Fact]
    public void Completing_the_accounts_step_forgets_the_person()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);
        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, RequestedAt.PlusDays(1));

        erasure.CompleteStep(ErasureModule.Keycloak, RequestedAt.PlusDays(2));

        erasure.Person().ShouldBeNull();
    }

    /// <summary>#539: any other module's step leaves the person held.</summary>
    [Theory]
    [InlineData("organisation")]
    [InlineData("compliance")]
    [InlineData("editorial")]
    [InlineData("learning")]
    [InlineData("certification")]
    public void Completing_another_step_keeps_the_person(string module)
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);
        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, RequestedAt.PlusDays(1));

        erasure.CompleteStep(ErasureModule.From(module), RequestedAt.PlusDays(2));

        erasure.Pending().Person.ShouldBe(Person);
    }

    [Fact]
    public void A_confirmation_handled_again_stays_as_it_was()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);
        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, RequestedAt.PlusDays(1));

        erasure.ConfirmationHandled(ErasureConfirmation.NoAddress, RequestedAt.PlusDays(2));

        erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.Mailed);
        erasure.Handled().HandledAt.ShouldBe(RequestedAt.PlusDays(1));
    }

    [Fact]
    public void A_step_completed_twice_is_recorded_once()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);

        erasure.CompleteStep(ErasureModule.Organisation, RequestedAt.PlusDays(1));
        erasure.CompleteStep(ErasureModule.Organisation, RequestedAt.PlusDays(2));

        var step = erasure.Steps.ShouldHaveSingleItem();
        step.Module.ShouldBe(ErasureModule.Organisation);
        step.CompletedAt.ShouldBe(RequestedAt.PlusDays(1));
    }

    [Fact]
    public void Steps_of_different_modules_are_each_recorded()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);

        erasure.CompleteStep(ErasureModule.Organisation, RequestedAt.PlusDays(1));
        erasure.CompleteStep(ErasureModule.From("compliance"), RequestedAt.PlusDays(2));

        erasure.Steps.Select(step => step.Module.Value).ShouldBe(["organisation", "compliance"], ignoreOrder: true);
    }

    [Fact]
    public void The_confirmation_is_handled_once()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);

        erasure.ConfirmationHandled(ErasureConfirmation.Mailed, RequestedAt.PlusDays(1));
        erasure.ConfirmationHandled(ErasureConfirmation.NoAddress, RequestedAt.PlusDays(2));

        erasure.Handled().Outcome.ShouldBe(ErasureConfirmation.Mailed);
        erasure.Handled().HandledAt.ShouldBe(RequestedAt.PlusDays(1));
    }

    [Theory]
    [InlineData("organisation")]
    [InlineData("compliance")]
    [InlineData("certification")]
    [InlineData("a")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmn")]
    public void An_erasure_module_is_lower_case_letters(string name)
    {
        ErasureModule.From(name).Value.ShouldBe(name);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("Organisation")]
    [InlineData("compliance1")]
    [InlineData("key-cloak")]
    [InlineData("abcdefghijklmnopqrstuvwxyzabcdefghijklmno")]
    public void Anything_else_is_no_erasure_module(string name)
    {
        Should.Throw<GuardException>(() => ErasureModule.From(name));
    }

    [Fact]
    public void The_organisation_module_is_named_organisation()
    {
        ErasureModule.Organisation.Value.ShouldBe("organisation");
        ErasureModule.Organisation.ShouldBe(ErasureModule.From("organisation"));
    }

    /// <summary>#115 slice 6: the Keycloak account's consumer asks whether its step is recorded before it calls Keycloak.</summary>
    [Fact]
    public void HasCompleted_is_true_once_the_step_is_recorded_and_false_before()
    {
        var erasure = Erasure.Request(ErasureIdentifier.New(), Person, Support, RequestedAt);
        erasure.CompleteStep(ErasureModule.Organisation, RequestedAt.PlusDays(1));

        erasure.HasCompleted(ErasureModule.Keycloak).ShouldBeFalse("the keycloak step is not recorded yet");
        erasure.HasCompleted(ErasureModule.Organisation).ShouldBeTrue("the organisation step is recorded");

        erasure.CompleteStep(ErasureModule.Keycloak, RequestedAt.PlusDays(2));

        erasure.HasCompleted(ErasureModule.Keycloak).ShouldBeTrue("the keycloak step is recorded");
        erasure.HasCompleted(ErasureModule.From("keycloak")).ShouldBeTrue("a module is the same module by its name");
    }

    [Fact]
    public void An_erasure_id_is_never_empty()
    {
        Should.Throw<GuardException>(() => ErasureIdentifier.From(Guid.Empty));
        var id = Guid.CreateVersion7();
        ErasureIdentifier.From(id).Value.ShouldBe(id);
        ErasureIdentifier.New().ShouldNotBe(ErasureIdentifier.New());
    }

    [Fact]
    public void A_count_of_requested_erasures_is_never_negative()
    {
        RequestedErasureCount.From(0).Next().ShouldBe(RequestedErasureCount.From(1));
        Should.Throw<GuardException>(() => RequestedErasureCount.From(-1));
    }
}

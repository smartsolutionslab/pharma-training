using System.Reflection;

namespace SmartSolutionsLab.PharmaTraining.Contracts.Tests;

/// <summary>
/// Every integration event in src/Contracts has a wire test (#695): a test named <c>&lt;Event&gt;_survives_the_wire</c>,
/// which sends it through <see cref="Wire.ShouldSurviveTheWire{TEvent}"/>, so a member renamed or retyped breaks a test
/// here, not a consumer in another service.
/// </summary>
public class EveryIntegrationEventHasAWireTestTests
{
    private const string Suffix = "_survives_the_wire";

    [Fact]
    public void Every_integration_event_in_the_contracts_has_a_wire_test()
    {
        var tests = typeof(Wire).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Where(method => method.GetCustomAttributes<FactAttribute>(inherit: true).Any())
            .Select(method => method.Name)
            .ToList();

        var untested = typeof(IntegrationEvent).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false } && type.IsAssignableTo(typeof(IntegrationEvent)))
            .Where(type => !tests.Any(test => test.StartsWith(type.Name + Suffix, StringComparison.Ordinal)))
            .Select(type => type.FullName)
            .Order(StringComparer.Ordinal)
            .ToList();

        untested.ShouldBeEmpty(
            $"Each integration event needs a test named <Event>{Suffix} that sends it through Wire.ShouldSurviveTheWire.");
    }

    [Fact]
    public void The_contracts_hold_integration_events_to_check() =>
        typeof(IntegrationEvent).Assembly.GetTypes()
            .Count(type => type is { IsAbstract: false } && type.IsAssignableTo(typeof(IntegrationEvent)))
            .ShouldBeGreaterThan(30);
}

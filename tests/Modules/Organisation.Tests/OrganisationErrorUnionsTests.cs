using System.Reflection;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Application;
using SmartSolutionsLab.PharmaTraining.Modules.Organisation.Domain.Pharmacies;

namespace SmartSolutionsLab.PharmaTraining.Modules.Organisation.Tests;

/// <summary>
/// #700: every way an Organisation operation refuses is a closed union, mapped without a discard arm, so a new error
/// fails the build until it has a status instead of answering 500 at run time.
/// </summary>
public class OrganisationErrorUnionsTests
{
    [Fact]
    public void No_aggregate_operation_refuses_with_an_open_domain_error()
    {
        var open = typeof(Pharmacy).Assembly.GetTypes()
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(method => method.ReturnType.IsGenericType
                && method.ReturnType.GetGenericArguments().Last() == typeof(DomainError))
            .Select(method => $"{method.DeclaringType!.Name}.{method.Name}")
            .Distinct()
            .Order();

        open.ShouldBeEmpty();
    }

    [Fact]
    public void Pharmacy_failures_map_no_open_domain_error()
    {
        var open = typeof(PharmacyFailures).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(DomainError)))
            .Select(method => method.Name);

        open.ShouldBeEmpty();
    }
}

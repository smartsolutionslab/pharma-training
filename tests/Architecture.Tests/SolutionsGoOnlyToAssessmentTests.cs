using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Probes;
using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using SmartSolutionsLab.PharmaTraining.Contracts.Editorial;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

public class SolutionsGoOnlyToAssessmentTests
{
    [Fact]
    public void A_consumer_of_the_test_definition_outside_assessment_fails_the_rule()
    {
        var violations = SolutionsGoOnlyToAssessment.Violations(
            [typeof(ProbeTestDefinitionConsumer)],
            "Assessment.").ToList();

        violations.ShouldHaveSingleItem().ShouldContain(nameof(ProbeTestDefinitionConsumer));
    }

    [Fact]
    public void A_consumer_of_the_test_definition_inside_the_allowed_module_passes_the_rule()
    {
        var probeAssembly = typeof(ProbeTestDefinitionConsumer).Assembly.GetName().Name ?? string.Empty;

        SolutionsGoOnlyToAssessment.Violations([typeof(ProbeTestDefinitionConsumer)], probeAssembly).ShouldBeEmpty();
    }

    [Fact]
    public void A_consumer_in_an_assembly_whose_name_only_begins_with_the_allowed_one_fails_the_rule()
    {
        var probeAssembly = typeof(ProbeTestDefinitionConsumer).Assembly.GetName().Name ?? string.Empty;

        var violations = SolutionsGoOnlyToAssessment.Violations(
            [typeof(ProbeTestDefinitionConsumer)],
            probeAssembly[..^1]).ToList();

        violations.ShouldHaveSingleItem().ShouldContain(nameof(ProbeTestDefinitionConsumer));
    }

    [Fact]
    public void A_consumer_that_inherits_its_handler_fails_the_rule()
    {
        var violations = SolutionsGoOnlyToAssessment.Violations(
            [typeof(ProbeInheritedTestDefinitionConsumer)],
            "Assessment.").ToList();

        violations.ShouldHaveSingleItem().ShouldContain(nameof(ProbeInheritedTestDefinitionConsumer));
    }

    [Fact]
    public void The_allowed_module_is_the_real_assessment_application_and_no_other()
    {
        var allowed = ArchitectureModel.Load().ModuleAssemblies
            .Select(assembly => assembly.GetName().Name)
            .Where(name => name == SolutionsGoOnlyToAssessment.AllowedAssembly)
            .ToList();

        allowed.ShouldBe(["SmartSolutionsLab.PharmaTraining.Modules.Assessment.Application"]);
    }

    /// <summary>#547: test definition V2 carries a URL to the solutions, so only Assessment may consume it, as V1.</summary>
    [Fact]
    public void A_consumer_of_test_definition_v2_outside_assessment_fails_the_rule()
    {
        var violations = SolutionsGoOnlyToAssessment.Violations(
            [typeof(ProbeTestDefinitionV2Consumer)],
            "Assessment.").ToList();

        violations.ShouldHaveSingleItem().ShouldContain(nameof(ProbeTestDefinitionV2Consumer));
        violations.ShouldHaveSingleItem().ShouldContain(nameof(TestDefinitionPublishedV2));
    }

    /// <summary>#547: the test definition document holds the solutions themselves; a consumer outside Assessment that takes it fails.</summary>
    [Fact]
    public void A_consumer_that_takes_the_test_definition_document_outside_assessment_fails_the_rule()
    {
        var violations = SolutionsGoOnlyToAssessment.Violations(
            [typeof(ProbeTestDefinitionContentConsumer)],
            "Assessment.").ToList();

        violations.ShouldHaveSingleItem().ShouldContain(nameof(ProbeTestDefinitionContentConsumer));
        violations.ShouldHaveSingleItem().ShouldContain(nameof(TestDefinitionContentV1));
    }

    [Fact]
    public void Consumers_of_test_definition_v2_and_its_document_inside_the_allowed_module_pass_the_rule()
    {
        var probeAssembly = typeof(ProbeTestDefinitionV2Consumer).Assembly.GetName().Name ?? string.Empty;

        SolutionsGoOnlyToAssessment.Violations(
            [typeof(ProbeTestDefinitionV2Consumer), typeof(ProbeTestDefinitionContentConsumer)],
            probeAssembly).ShouldBeEmpty();
    }

    [Fact]
    public void The_rule_names_both_test_definitions_and_the_document_it_guards()
    {
        var description = new SolutionsGoOnlyToAssessment().Description;

        description.ShouldContain(nameof(TestDefinitionPublishedV1));
        description.ShouldContain(nameof(TestDefinitionPublishedV2));
        description.ShouldContain(nameof(TestDefinitionContentV1));
    }

    [Fact]
    public void A_consumer_of_the_course_content_anywhere_passes_the_rule()
    {
        SolutionsGoOnlyToAssessment.Violations([typeof(ProbeCourseVersionConsumer)], "Assessment.").ShouldBeEmpty();
    }
}

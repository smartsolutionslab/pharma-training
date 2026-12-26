using SmartSolutionsLab.PharmaTraining.Architecture.Tests.Rules;
using YamlDotNet.RepresentationModel;

namespace SmartSolutionsLab.PharmaTraining.Architecture.Tests;

/// <summary>
/// One publish job publishes both environments (#783), so a placeholder belongs to the environment the step that holds
/// it publishes (<c>-e production</c>), never to a guard, and never travels through <c>$GITHUB_ENV</c> to the other
/// environment's publish. Each <c>deploy.yml</c> fixture has the jobs <c>staging</c> and <c>production</c>.
/// </summary>
public class DeployWorkflowSetsEveryPublishedParameterTests
{
    [Theory]
    [InlineData("-e production")]
    [InlineData("--environment production")]
    [InlineData("-e \"production\"")]
    [InlineData("-e 'production'")]
    [InlineData("--environment=production")]
    [InlineData("-e=production")]
    public void A_placeholder_of_a_step_that_publishes_production_is_required_of_production_alone(string environment)
    {
        var publish = Parse($$$"""
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    env:
                      Parameters__smtp-host: placeholder
                    run: |
                      "$HOME/.aspire/bin/aspire" publish {{{environment}}} -o publish/production/first --no-build
            """);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(publish, Deploy([], []), []).ToList();

        violations.ShouldBe(["deploy.yml job 'production' does not set Parameters__smtp-host, which publish.yml sets for production."]);
    }

    [Theory]
    [InlineData("-e \"${{ matrix.environment }}\"", "matrix.environment")]
    [InlineData("-e \"$ENVIRONMENT\"", "$ENVIRONMENT")]
    [InlineData("", "none")]
    public void A_publish_whose_environment_cannot_be_read_is_refused_and_named(
        string environment,
        string shown)
    {
        var publish = Parse($$$"""
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
                  - name: Publish the chosen environment
                    run: |
                      "$HOME/.aspire/bin/aspire" publish {{{environment}}} -o publish/chosen --no-build
            """);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(publish, Deploy([], []), []).ToList();

        var violation = violations.ShouldHaveSingleItem();
        violation.ShouldStartWith("publish.yml step 'Publish the chosen environment' runs aspire publish for an environment this rule cannot read (");
        violation.ShouldContain(shown);
    }

    [Fact]
    public void A_publish_of_an_environment_no_deploy_job_deploys_is_refused()
    {
        const string yaml = """
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
                  - name: Publish prod
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e prod -o publish/prod/first --no-build
            """;

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(Parse(yaml), Deploy([], []), []).ToList();

        violations.ShouldBe(["publish.yml publishes the environment 'prod', which no job of deploy.yml deploys; its parameters would be required of none."]);
    }

    [Fact]
    public void A_deployed_environment_publish_yml_never_publishes_is_refused()
    {
        const string yaml = """
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
            """;

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(Parse(yaml), Deploy([], []), []).ToList();

        violations.ShouldBe(["publish.yml never publishes 'production', which deploy.yml deploys; nothing checks its Bicep or names its parameters."]);
    }

    [Fact]
    public void A_placeholder_of_a_step_that_publishes_nothing_is_required_of_every_deploy_job_whatever_guards_it()
    {
        const string yaml = """
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Placeholders for production's relay
                    if: matrix.environment == 'production'
                    env:
                      Parameters__smtp-host: placeholder
                    run: echo "The relay's placeholders are set."
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
            """;

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(Parse(yaml), Deploy([], []), []).ToList();

        violations.ShouldBe(
            [
                "deploy.yml job 'staging' does not set Parameters__smtp-host, which publish.yml sets for staging.",
                "deploy.yml job 'production' does not set Parameters__smtp-host, which publish.yml sets for production.",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void A_placeholder_written_to_GITHUB_ENV_is_refused_naming_the_step_and_the_parameter()
    {
        const string yaml = """
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Placeholders for production's relay
                    if: matrix.environment == 'production'
                    run: |
                      {
                        echo "Parameters__smtp-host=placeholder"
                        echo "Parameters__smtp-username=placeholder"
                      } >> "$GITHUB_ENV"
                  - name: Placeholders for staging's Mailpit
                    if: matrix.environment == 'staging'
                    run: echo "Parameters__mailpit-ui-auth=placeholder:placeholder" >> "$GITHUB_ENV"
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
            """;
        string[] written = ["Parameters__smtp-host", "Parameters__smtp-username", "Parameters__mailpit-ui-auth"];

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(
            Parse(yaml),
            Deploy(written, written),
            []).ToList();

        violations.ShouldBe(
            [
                WrittenToGitHubEnv("Placeholders for production's relay", "Parameters__smtp-host"),
                WrittenToGitHubEnv("Placeholders for production's relay", "Parameters__smtp-username"),
                WrittenToGitHubEnv("Placeholders for staging's Mailpit", "Parameters__mailpit-ui-auth"),
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void A_publish_continued_over_several_lines_still_names_its_environment()
    {
        const string yaml = """
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    env:
                      Parameters__smtp-host: placeholder
                    run: |
                      "$HOME/.aspire/bin/aspire" publish \
                        --apphost src/AppHost/AppHost.csproj \
                        -e production \
                        -o publish/production/first --non-interactive --nologo --no-build
            """;

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(
            Parse(yaml),
            Deploy([], ["Parameters__smtp-host"]),
            []).ToList();

        violations.ShouldBeEmpty();
    }

    // A line whose first non-blank character is '#' is a comment: the rule reads text, not shell, and skips it.
    [Theory]
    [InlineData("")]
    [InlineData("    ")]
    public void A_commented_out_publish_publishes_nothing(string indent)
    {
        var publish = Parse($$$"""
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      echo "Staging is not published while its relay is replaced."
                      {{{indent}}}# "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
            """);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(publish, Deploy([], []), []).ToList();

        violations.ShouldBe(["publish.yml never publishes 'staging', which deploy.yml deploys; nothing checks its Bicep or names its parameters."]);
    }

    [Fact]
    public void A_commented_out_publish_whose_environment_cannot_be_read_is_not_refused()
    {
        const string yaml = """
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      # "$HOME/.aspire/bin/aspire" publish -e "${{ matrix.environment }}" -o publish/chosen --no-build
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
            """;

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(Parse(yaml), Deploy([], []), []).ToList();

        violations.ShouldBeEmpty();
    }

    [Fact]
    public void One_job_that_publishes_each_environment_with_its_own_placeholders_passes()
    {
        const string yaml = """
            name: publish
            on:
              push:
                branches: [main]
              pull_request:
                paths:
                  - src/AppHost/**
            permissions:
              contents: read
            jobs:
              publish:
                runs-on: ubuntu-latest
                timeout-minutes: 20
                env:
                  Parameters__postgres-username: placeholder
                  Parameters__postgres-password: placeholder
                  Parameters__database-roles-key: placeholder-database-roles-key-32-characters
                  Parameters__keycloak-admin-password: placeholder
                  Parameters__keycloak-erasure-client-secret: placeholder
                  Parameters__keycloak-edge-client-secret: placeholder
                  Parameters__smtp-from: placeholder
                  Parameters__owner-address: placeholder@example.com
                  Parameters__frontend-url: https://placeholder.example
                  Parameters__azure-openai-endpoint: https://eu.api.openai.com/v1
                  Parameters__azure-openai-api-key: placeholder
                steps:
                  - uses: actions/checkout@3d3c42e5aac5ba805825da76410c181273ba90b1 # v7.0.1
                    with:
                      persist-credentials: false
                  - uses: actions/setup-dotnet@0f4a354dd5547a28c70b7853dbd95d5b67886e73 # v6.1.0
                    with:
                      global-json-file: global.json
                  - name: The Aspire CLI
                    run: |
                      dotnet tool install aspire.cli --version 17.0.0 --tool-path "$HOME/.aspire/bin"
                      "$HOME/.aspire/bin/aspire" setup --install-path "$HOME/.aspire"
                  - name: Build the AppHost
                    id: build
                    run: dotnet build src/AppHost/AppHost.csproj --nologo
                  - name: Publish staging
                    id: publish-staging
                    env:
                      Parameters__mailpit-ui-auth: placeholder:placeholder
                    run: |
                      "$HOME/.aspire/bin/aspire" publish --apphost src/AppHost/AppHost.csproj -e staging -o publish/staging/first --non-interactive --nologo --no-build
                  - name: Publish staging again
                    id: publish-staging-again
                    env:
                      Parameters__mailpit-ui-auth: placeholder:placeholder
                    run: |
                      "$HOME/.aspire/bin/aspire" publish --apphost src/AppHost/AppHost.csproj -e staging -o publish/staging/second --non-interactive --nologo --no-build
                  - name: Staging's publishes wrote the same files
                    id: staging-same
                    run: diff -r publish/staging/first publish/staging/second
                  - name: Staging's Bicep compiles
                    run: |
                      count=0
                      while IFS= read -r -d '' file; do
                        az bicep build --file "$file" --stdout > /dev/null
                        count=$((count + 1))
                      done < <(find publish/staging/first -name '*.bicep' -print0)
                      test "$count" -gt 1
                  - uses: actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2
                    if: ${{ !cancelled() && hashFiles('publish/staging/first/main.bicep') != '' }}
                    with:
                      name: bicep-staging
                      path: publish/staging/first
                  - name: Publish production
                    id: publish-production
                    if: ${{ !cancelled() && steps.build.outcome == 'success' }}
                    env:
                      Parameters__smtp-host: placeholder
                      Parameters__smtp-username: placeholder
                      Parameters__smtp-password: placeholder
                    run: |
                      "$HOME/.aspire/bin/aspire" publish --apphost src/AppHost/AppHost.csproj -e production -o publish/production/first --non-interactive --nologo --no-build
                  - name: Publish production again
                    id: publish-production-again
                    if: ${{ !cancelled() && steps.publish-production.outcome == 'success' }}
                    env:
                      Parameters__smtp-host: placeholder
                      Parameters__smtp-username: placeholder
                      Parameters__smtp-password: placeholder
                    run: |
                      "$HOME/.aspire/bin/aspire" publish --apphost src/AppHost/AppHost.csproj -e production -o publish/production/second --non-interactive --nologo --no-build
                  - name: Production's publishes wrote the same files
                    id: production-same
                    if: ${{ !cancelled() && steps.publish-production-again.outcome == 'success' }}
                    run: diff -r publish/production/first publish/production/second
                  - name: Production's Bicep compiles
                    if: ${{ !cancelled() && steps.production-same.outcome == 'success' }}
                    run: |
                      count=0
                      while IFS= read -r -d '' file; do
                        az bicep build --file "$file" --stdout > /dev/null
                        count=$((count + 1))
                      done < <(find publish/production/first -name '*.bicep' -print0)
                      test "$count" -gt 1
                  - uses: actions/upload-artifact@cf430e030ddbb5b0abf93d22962f4752f3646cd9 # v7.0.2
                    if: ${{ !cancelled() && hashFiles('publish/production/first/main.bicep') != '' }}
                    with:
                      name: bicep-production
                      path: publish/production/first
                  - name: Why a publish failed
                    if: failure()
                    run: grep -h -A3 '\[FAIL\]' "$HOME"/.aspire/logs/*.log || true
            """;
        string[] common =
        [
            "Parameters__postgres-username",
            "Parameters__postgres-password",
            "Parameters__database-roles-key",
            "Parameters__keycloak-admin-password",
            "Parameters__keycloak-erasure-client-secret",
            "Parameters__keycloak-edge-client-secret",
            "Parameters__smtp-from",
            "Parameters__owner-address",
            "Parameters__frontend-url",
            "Parameters__azure-openai-endpoint",
            "Parameters__azure-openai-api-key",
        ];
        var deploy = Deploy(
            [.. common, "Parameters__mailpit-ui-auth"],
            [.. common, "Parameters__smtp-host", "Parameters__smtp-username", "Parameters__smtp-password"]);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(
            Parse(yaml),
            deploy,
            ["billing"]).ToList();

        violations.ShouldBeEmpty();
    }

    // Characterisation of the checks #783 keeps as they are: these may pass before the change.
    [Theory]
    [InlineData("workflow")]
    [InlineData("job")]
    public void A_placeholder_of_the_workflow_or_the_job_is_required_of_every_deploy_job(string level)
    {
        var workflowEnv = level == "workflow" ? "env: { Parameters__frontend-url: placeholder }" : string.Empty;
        var jobEnv = level == "job" ? "env: { Parameters__frontend-url: placeholder }" : string.Empty;
        var publish = Parse($$$"""
            name: publish
            {{{workflowEnv}}}
            jobs:
              publish:
                runs-on: ubuntu-latest
                {{{jobEnv}}}
                steps:
                  - name: Publish staging
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
            """);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(publish, Deploy([], []), []).ToList();

        violations.Count.ShouldBe(2);
        violations.ShouldContain(violation => violation.StartsWith(
            "deploy.yml job 'staging' does not set Parameters__frontend-url, which publish.yml sets",
            StringComparison.Ordinal));
        violations.ShouldContain(violation => violation.StartsWith(
            "deploy.yml job 'production' does not set Parameters__frontend-url, which publish.yml sets",
            StringComparison.Ordinal));
    }

    // A script may write what it names to $GITHUB_ENV, which every later step reads, so it counts for every environment,
    // whichever the step publishes.
    [Theory]
    [InlineData("staging")]
    [InlineData("production")]
    public void A_parameter_a_step_script_names_is_required_of_every_deploy_job(string environment)
    {
        const string named = "env \"Parameters__mailpit-ui-auth=placeholder:placeholder\" ";
        var staging = environment == "staging" ? named : string.Empty;
        var production = environment == "production" ? named : string.Empty;
        var publish = Parse($$$"""
            name: publish
            jobs:
              publish:
                runs-on: ubuntu-latest
                steps:
                  - name: Publish staging
                    run: |
                      {{{staging}}}"$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
                  - name: Publish production
                    run: |
                      {{{production}}}"$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
            """);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(publish, Deploy([], []), []).ToList();

        violations.ShouldBe(
            [
                "deploy.yml job 'staging' does not set Parameters__mailpit-ui-auth, which publish.yml sets for staging.",
                "deploy.yml job 'production' does not set Parameters__mailpit-ui-auth, which publish.yml sets for production.",
            ],
            ignoreOrder: true);
    }

    [Fact]
    public void A_deploy_parameter_taken_from_a_secret_of_another_name_is_refused()
    {
        const string deploy = """
            name: deploy
            jobs:
              staging:
                environment: staging
                steps:
                  - name: Deploy staging
                    env:
                      Parameters__postgres-password: ${{ secrets.DATABASE_PASSWORD }}
                    run: aspire deploy -e staging
              production:
                environment: production
                steps:
                  - name: Deploy production
                    env:
                      Parameters__postgres-password: ${{ secrets.POSTGRES_PASSWORD }}
                    run: aspire deploy -e production
            """;

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(
            PublishesBoth("Parameters__postgres-password"),
            Parse(deploy),
            []).ToList();

        violations.ShouldHaveSingleItem().ShouldBe(
            "deploy.yml sets Parameters__postgres-password to '${{ secrets.DATABASE_PASSWORD }}'; it comes from ${{ secrets.POSTGRES_PASSWORD }} or ${{ vars.POSTGRES_PASSWORD }}.");
    }

    [Fact]
    public void A_deploy_parameter_that_names_a_module_is_refused()
    {
        var deploy = Deploy(["Parameters__messaging-billing-password"], []);

        var violations = DeployWorkflowSetsEveryPublishedParameter.Violations(
            PublishesBoth(),
            deploy,
            ["billing"]).ToList();

        violations.ShouldHaveSingleItem().ShouldBe(
            "deploy.yml names a module in Parameters__messaging-billing-password; set the per-module parameters in a loop over src/Services/*/Host/Host.csproj, as publish.yml does.");
    }

    private static string WrittenToGitHubEnv(
        string step,
        string parameter) =>
        $"publish.yml step '{step}' writes {parameter} to $GITHUB_ENV, which every later step reads, the other environment's publish included; set it in the env of the steps that publish its environment.";

    /// <summary>A publish.yml with one step per environment and, in its job's env, the placeholders given.</summary>
    private static YamlNode PublishesBoth(params string[] placeholders) => Parse($$$"""
        name: publish
        jobs:
          publish:
            runs-on: ubuntu-latest
            env: { {{{string.Join(", ", placeholders.Select(placeholder => $"{placeholder}: placeholder"))}}} }
            steps:
              - name: Publish staging
                run: |
                  "$HOME/.aspire/bin/aspire" publish -e staging -o publish/staging/first --no-build
              - name: Publish production
                run: |
                  "$HOME/.aspire/bin/aspire" publish -e production -o publish/production/first --no-build
        """);

    /// <summary>A deploy.yml whose jobs staging and production set the parameters given, each from its own secret.</summary>
    private static YamlNode Deploy(
        IEnumerable<string> staging,
        IEnumerable<string> production) => Parse($$$"""
        name: deploy
        jobs:
          staging:
            environment: staging
            steps:
              - name: Deploy staging
                env: { {{{string.Join(", ", staging.Select(FromItsOwnSecret))}}} }
                run: aspire deploy -e staging
          production:
            environment: production
            steps:
              - name: Deploy production
                env: { {{{string.Join(", ", production.Select(FromItsOwnSecret))}}} }
                run: aspire deploy -e production
        """);

    /// <summary><c>Parameters__smtp-host: "${{ secrets.SMTP_HOST }}"</c>, as an entry of a flow mapping.</summary>
    private static string FromItsOwnSecret(string parameter) =>
        $"{parameter}: \"${{{{ secrets.{parameter["Parameters__".Length..].Replace('-', '_').ToUpperInvariant()} }}}}\"";

    private static YamlNode Parse(string yaml)
    {
        var stream = new YamlStream();
        using var reader = new StringReader(yaml);
        stream.Load(reader);
        return stream.Documents[0].RootNode;
    }
}

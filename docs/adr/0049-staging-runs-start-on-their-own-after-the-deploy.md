# 0049: The staging runs start on their own after the deploy

**Status:** Accepted (the owner decided on 2026-11-30). Supersedes how `deploy.yml` started the end-to-end run (#130) and the demo seed (ADR 0042, #457).

## Context

- `deploy.yml` called `x1-staging.yml` and `demo-seed-staging.yml` as reusable workflows (`workflow_call`) after its staging job, passing no secrets (#442): their own jobs named `environment: staging` and were to read the environment's secrets themselves. The rule `StagingEndToEndRunTakesNoSecretsFromItsCaller` held that, on the premise that "GitHub gives them to the called job that names it".
- The premise is false. In deploy run 46309892789 both called jobs got the staging environment's variables (`FRONTEND_URL`, `X1_KEYCLOAK_URL`, `X1_MAILPIT_URL`) and none of its secrets: `E2E_MAILPIT_AUTH` and `DemoSeeder__MailpitAuth`, both from `MAILPIT_UI_AUTH`, were empty, although the staging job of the same run read `MAILPIT_UI_AUTH` (Mailpit answers 401 behind it). `x1-staging.yml` started by hand (run 46311231724) got `MAILPIT_UI_AUTH`; only `X1_RUNNER_SECRET`, not yet set, was missing. Called from `deploy.yml`, neither run could ever succeed.
- `secrets: inherit` would hand each of them every secret the deploy holds, the Azure identity's among them (#442). `deploy.yml` starting them with `gh workflow run` would need `actions: write`, with which it could start any workflow.

## Decision

- **Each staging run starts on its own once a `deploy` run on `main` completes** (`on: workflow_run`, `workflows: [deploy]`, `types: [completed]`, `branches: [main]`), or by hand (`workflow_dispatch`). As a run of its own, its job gets the staging environment's secrets. `deploy.yml` neither calls nor waits for either, needs no new permission, and hands them nothing.
- **Its job runs only when that deploy succeeded** (`if: github.event_name == 'workflow_dispatch' || github.event.workflow_run.conclusion == 'success'`), and **checks out the commit the deploy deployed** (`ref: github.event.workflow_run.head_sha || github.sha`), so the tests and the seed plan match what staging runs, not a later `main`.
- The rule `StagingRunsStartOnTheirOwnAfterTheDeploy` replaces `StagingEndToEndRunTakesNoSecretsFromItsCaller` and holds all of it for both workflows, and that no workflow calls either one. `DemoSeedRunsOnStagingAlone` takes `workflow_run` in place of `workflow_call`.

## Consequences

- The end-to-end run's and the seed's results are runs of their own beside the deploy run, not jobs in it.
- `workflow_run` fires when the whole deploy run completes. A run with `production` checked completes only after production, so its staging gets tested after production's reviewers approved. Production's reviewers therefore approve after a staging-only run's `x1-staging` run is green: deploy staging alone first, then start the run with `production` (README).
- A deploy that fails starts both workflows, whose job is then skipped.

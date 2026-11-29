# 0048: Staging has the Aspire dashboard

**Status:** Accepted (the owner decided on 2026-11-29). Supersedes in part ADR 0005 ("without the Aspire dashboard"), for staging alone.

## Context

- ADR 0005 deployed no Aspire dashboard: it shows logs and traces, personal data among them, and staging's and production's were read from Log Analytics alone (`az containerapp logs show`, KQL in the portal).
- Locally, the AppHost's dashboard is where every resource's logs, traces and metrics are read. On staging the owner wants the same.
- Azure Container Apps runs the Aspire dashboard as a component of the environment (`Microsoft.App/managedEnvironments/dotNetComponents`, `componentType: AspireDashboard`). It is not a Container App of the application's and has no public, anonymous address: Azure signs whoever opens it in, and only someone with a role on the environment gets in. Aspire writes it with `WithDashboard()` and sends every app's telemetry to it.
- Staging holds test and demo data (ADR 0042) and the staging end-to-end run's users (#130), not real people's. Production will.

## Decision

- **Staging's Container Apps environment has the Aspire dashboard; production's has none** (`src/AppHost/Wiring/ContainerAppsEnvironment.cs`, `WithDashboard(builder.Environment.EnvironmentName == DatabaseServerSize.Staging)`). `AppHostComputeTests` holds both: staging's environment module declares `aspire-dashboard`, production's does not.
- Production's logs and traces stay in Log Analytics, as ADR 0005 has it. A dashboard there is a decision of its own, once real data is in it.

## Consequences

- Whoever may open staging's dashboard is whoever holds a role on its environment: today the owner, and the deploy identity, which is no person. Granting someone Reader or more on staging's resource group lets them read every log and trace there.
- Staging's apps send their telemetry to the dashboard too; it keeps what it shows in memory, so a restart of the component empties it, while Log Analytics keeps the logs.
- The README names how to find its address.

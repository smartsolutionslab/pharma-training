# 0047: A subscription of its own, in North Europe

**Status:** Accepted (the owner decided on 2026-11-29). Supersedes [0046](0046-deployments-are-in-sweden-central-again.md): the application is deployed to its own subscription, in `northeurope`.

## Context

- The first subscription allows one Container Apps environment in all (`MaxNumberOfGlobalEnvironmentsInSubExceeded`, ADR 0046), and another application holds it. Its support plan is Free, so a quota request can be filed in the portal only, not through the API.
- The owner created a second Pay-As-You-Go subscription in the same tenant for this application alone.
- A probe in the new subscription on 2026-11-29 (each resource created and deleted at once):
  - Container Apps environment, Sweden Central: created.
  - PostgreSQL Flexible Server `Standard_B2s`: created in North Europe, Poland Central and Spain Central; refused in Sweden Central (`RegionalAllocationFailed`, which the first subscription had created there the same day), France Central (`SkuNotAvailable`) and Germany West Central.
- Capacity and restrictions are per subscription as much as per region: the same size in the same region was created in one subscription and refused in the other.
- In the first subscription, North Europe had already taken everything up to the environment: the server, the Key Vault, the registry, the network with its private endpoints, every identity.

## Decision

- **The application has a subscription of its own**, which the `staging` environment's variable `AZURE_SUBSCRIPTION_ID` names. The deploy identity (the Entra app and its federated credentials) belongs to the tenant and stays; its two role assignments are on the resource group in the new subscription (README, "Deploy to Azure", step 3).
- **Staging and production are deployed to North Europe.** `deploy.yml` sets `Azure__Location: northeurope` in both jobs and refuses a resource group that exists elsewhere; the architecture rule `DeployWorkflowDeploysStagingThenApprovedProduction` holds it to that. Poland Central and Spain Central are the alternatives the probe found.

## Consequences

- Nothing of this application is left in the first subscription.
- The new subscription very likely allows one Container Apps environment too: production needs a quota request there, or a subscription of its own.

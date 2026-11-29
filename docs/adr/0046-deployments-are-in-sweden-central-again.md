# 0046: Deployments are in Sweden Central, chosen by a probe

**Status:** Superseded by [0047](0047-a-subscription-of-its-own-in-north-europe.md) (2026-11-29): a subscription of its own, in North Europe. Was: accepted (the owner decided on 2026-11-29). Supersedes [0044](0044-deployments-are-in-north-europe.md): staging and production are deployed to `swedencentral`.

## Context

- Every region tried so far failed for a reason of its own: Germany West Central and West Europe refuse PostgreSQL Flexible Server to the subscription (`OfferRestricted`), Sweden Central had no capacity on 2026-11-27 (ADR 0043), France Central refused the size (`SkuNotAvailable`, ADR 0045), and North Europe refused the Container Apps environment (ADR 0044).
- North Europe's refusal named the region (`MaxNumberOfRegionalEnvironmentsInSubExceeded`), but it is the whole subscription's: on 2026-11-29 a probe created a Container Apps environment in Sweden Central, Poland Central, Spain Central and Italy North, and each was refused with `MaxNumberOfGlobalEnvironmentsInSubExceeded`. The subscription may have one environment in all, and another application holds it. A quota request (Azure Container Apps) asks for the subscription-wide limit to be raised; no region helps until it is.
- The same probe created a PostgreSQL Flexible Server, `Standard_B2s`, Burstable, in each of those regions: Sweden Central, Poland Central and Spain Central succeeded, Italy North refused it (`SkuNotAvailable`). Everything the probe created was deleted, as was everything earlier deploys had created, so the deploy starts from an empty resource group.

## Decision

- **Staging and production are deployed to Sweden Central.** The probe created the server there, it is in the EU, and Azure OpenAI is offered there (ADR 0001). Poland Central and Spain Central are the alternatives the probe also found to work for the server. `deploy.yml` sets `Azure__Location: swedencentral` in both jobs and refuses a resource group that exists elsewhere; the architecture rule `DeployWorkflowDeploysStagingThenApprovedProduction` holds it to that. The AppHost still names no region (ADR 0005), and the server still names no zone.
- **Before choosing a region, probe it.** The regions' catalogues (`list-skus`) and quota listings named sizes and limits the subscription was then refused; a server and an environment created and deleted at once are what tell.

## Consequences

- The first deploy waits for the subscription-wide Container Apps environment limit to be raised; until then it creates everything up to the environment and fails there.
- Staging deploys to `rg-pharma-training-staging`, created in Sweden Central with the deploy identity's two role assignments on it (README, "Deploy to Azure", step 3).
- Production needs a second environment, so the limit asked for is at least 3: the other application, staging and production.

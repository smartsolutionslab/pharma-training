#!/usr/bin/env bash
# Fails at once, naming each one, when the subscription has not registered a resource provider the deploy creates
# resources of (#576). Azure would otherwise refuse the first such resource minutes into the deploy, after the images were
# pushed and some apps redeployed: run 46933058551 stopped at provision-messaging with MissingSubscriptionRegistration for
# Microsoft.ServiceBus. deploy.yml runs it after azure/login, before it deploys, with the resource group in RESOURCE_GROUP.
#
# The deploying identity holds roles on its resource group alone, and reading a provider's registration is a
# subscription-wide read, so the check asks for the resource group's resources of one type of each provider instead:
# Azure answers that MissingSubscriptionRegistration too while the provider is not registered. Any other failure (no
# resource group yet, a refused request, an api-version Azure no longer serves) leaves the registration unknown, so it
# stops the deploy too, naming the answer: a check that could not look must not report that nothing is missing.
#
# The list is the README's one-time setup, step 1, provider for provider; the architecture rule
# DeployChecksTheResourceProvidersFirst keeps the two the same. One <provider>/<type>@<api-version> per line.
set -euo pipefail

if [ -z "${RESOURCE_GROUP:-}" ]; then
  echo "::error::RESOURCE_GROUP is empty; the environment has no variable AZURE_RESOURCE_GROUP."
  exit 1
fi

probes=(
  Microsoft.App/containerApps@2024-03-01
  Microsoft.OperationalInsights/workspaces@2023-09-01
  Microsoft.ContainerRegistry/registries@2023-07-01
  Microsoft.KeyVault/vaults@2023-07-01
  Microsoft.DBforPostgreSQL/flexibleServers@2024-08-01
  Microsoft.Storage/storageAccounts@2023-05-01
  Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31
  Microsoft.Network/virtualNetworks@2024-05-01
  Microsoft.ServiceBus/namespaces@2021-11-01
)

missing=0
unknown=0
for probe in "${probes[@]}"; do
  type="${probe%@*}"
  provider="${type%%/*}"
  url="/subscriptions/{subscriptionId}/resourceGroups/$RESOURCE_GROUP/providers/$type?api-version=${probe#*@}"
  if answer="$(az rest --method get --url "$url" --output none 2>&1)"; then
    continue
  fi

  if printf '%s' "$answer" | grep -q 'MissingSubscriptionRegistration'; then
    echo "::error::The subscription has not registered $provider. Someone who may register providers runs: az provider register --namespace $provider --wait (README, One-time setup, step 1)."
    missing=1
  else
    echo "::error::Could not check whether the subscription has registered $provider; asking for the resource group $RESOURCE_GROUP's ${type#*/} answered: $(printf '%s' "$answer" | head -n 1)"
    unknown=1
  fi
done

if [ "$missing" -ne 0 ] || [ "$unknown" -ne 0 ]; then
  exit 1
fi

echo "No resource provider the deploy needs is missing its registration."

#!/usr/bin/env bash
# Names what a deploy lacks before it starts (#451), never a value.
#
# By hand, before merging a new parameter or before an environment's first deploy:
#   bash .github/scripts/check-deploy-parameters.sh <owner/repository> [environment...]
# lists each GitHub environment's secrets and variables, and the repository's, and names every secret or variable that
# the environment's job in deploy.yml reads (${{ secrets.X }}, ${{ vars.X }}) and neither holds. Without environments
# it checks every one deploy.yml deploys. Needs gh, signed in as someone who may read the environments' secrets, and jq.
# Organisation secrets and variables are not listed; this repository keeps none.
#
# In a deploy job, before `aspire deploy`:
#   bash .github/scripts/check-deploy-parameters.sh --in-job
# reads the job's own Parameters__* instead, since the job's token may not list an environment's secrets: a secret or
# variable the environment lacks arrives empty. It also refuses a Keycloak client secret that is not 32 or more letters
# and digits, which the realm import would paste into realm.json as it is (ADR 0041).
#
# Prints each problem and exits 1 if there is one.
set -euo pipefail

in_job() {
  local missing failed=0 value
  missing="$(env | sed -n 's/^Parameters__\([^=]*\)=$/\1/p' | sort)"
  for name in $missing; do
    echo "::error::Parameters__$name is empty; set the environment's secret or variable $(printf '%s' "$name" | tr '[:lower:]-' '[:upper:]_')."
    failed=1
  done
  for name in keycloak-erasure-client-secret keycloak-edge-client-secret; do
    value="$(printenv "Parameters__$name" || true)"
    if ! grep -Eqx '[A-Za-z0-9]{32,}' <<< "$value"; then
      echo "::error::Parameters__$name must be 32 or more letters and digits (openssl rand -hex 32)."
      failed=1
    fi
  done
  return "$failed"
}

if [ "${1:-}" = --in-job ]; then
  in_job
  exit $?
fi

if [ $# -lt 1 ] || [[ "$1" != */* ]]; then
  echo "Usage: $0 <owner/repository> [environment...]   or   $0 --in-job" >&2
  exit 2
fi

repository="$1"
shift
deploy="$(cd "$(dirname "${BASH_SOURCE[0]}")/../workflows" && pwd)/deploy.yml"

# The jobs of deploy.yml, one block of lines each, tagged with the environment the job deploys.
job_environments() {
  awk '
    /^jobs:/ { in_jobs = 1; next }
    in_jobs && /^[^ #]/ { in_jobs = 0 }
    in_jobs && /^  [A-Za-z0-9_-]+:[[:space:]]*$/ { job = $1 }
    in_jobs && job != "" && /^    environment:[[:space:]]*/ { sub(/^    environment:[[:space:]]*/, ""); print $0 }
  ' "$deploy" | sort -u
}

# What the job deploying the environment reads: "secrets NAME" and "vars NAME", one per line.
job_references() {
  awk -v environment="$1" '
    /^jobs:/ { in_jobs = 1; next }
    in_jobs && /^[^ #]/ { in_jobs = 0 }
    in_jobs && /^  [A-Za-z0-9_-]+:[[:space:]]*$/ { if (matched) printf "%s", block; block = ""; matched = 0 }
    in_jobs {
      block = block $0 "\n"
      line = $0
      sub(/^[[:space:]]*/, "", line)
      if (line == "environment: " environment) matched = 1
    }
    END { if (matched) printf "%s", block }
  ' "$deploy" \
    | grep -oE '\$\{\{[[:space:]]*(secrets|vars)\.[A-Z0-9_]+[[:space:]]*\}\}' \
    | sed -E 's/^\$\{\{[[:space:]]*(secrets|vars)\.([A-Z0-9_]+).*/\1 \2/' \
    | grep -v '^secrets GITHUB_TOKEN$' \
    | sort -u
}

problems=0
errors="$(mktemp)"
trap 'rm -f "$errors"' EXIT

# The names a listing holds, one per line; nothing and a problem if it cannot be read.
names() {
  local path="$1" kind="$2" what="$3" listing
  if ! listing="$(gh api --paginate "$path?per_page=100" 2>"$errors")"; then
    echo "$what: could not list its $kind ($(head -n 1 "$errors"))." >&2
    return 1
  fi
  printf '%s' "$listing" | jq -r ".${kind}[].name"
}

known="$(job_environments)"
if [ $# -eq 0 ]; then
  set -- $known
fi

repository_secrets="$(names "/repos/$repository/actions/secrets" secrets "$repository")" || problems=1
repository_variables="$(names "/repos/$repository/actions/variables" variables "$repository")" || problems=1

for environment in "$@"; do
  if ! grep -qx -- "$environment" <<< "$known"; then
    echo "$environment: deploy.yml has no job that deploys it (it deploys: $(printf '%s' "$known" | tr '\n' ' '))."
    problems=1
    continue
  fi

  if ! secrets="$(names "/repos/$repository/environments/$environment/secrets" secrets "$environment" 2>&1)"; then
    echo "$secrets"
    problems=1
    continue
  fi
  if ! variables="$(names "/repos/$repository/environments/$environment/variables" variables "$environment" 2>&1)"; then
    echo "$variables"
    problems=1
    continue
  fi

  while read -r kind name; do
    [ -n "$name" ] || continue
    if [ "$kind" = secrets ]; then
      held="$(printf '%s\n%s\n' "$secrets" "$repository_secrets")"
      what=secret
    else
      held="$(printf '%s\n%s\n' "$variables" "$repository_variables")"
      what=variable
    fi
    # A here-string, not a pipe: grep -q stops at its first match, and under pipefail the writer's broken pipe would
    # count a secret the listing holds as missing.
    if ! grep -qx -- "$name" <<< "$held"; then
      echo "$environment: the $what $name is not set, in the environment or the repository; deploy.yml's job for $environment reads it."
      problems=1
    fi
  done < <(job_references "$environment")
done

if [ "$problems" -ne 0 ]; then
  exit 1
fi

echo "Every secret and variable the deploy jobs read is set: $*."

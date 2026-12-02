#!/usr/bin/env bash
# Runs one of the CI's parallel shards of tests/Integration.Tests, with code coverage for the gate (#519). One shard
# would take most of the backend job's limit; each shard starts the application once, in its own runner.
# Shards are planned from the classes the test host lists, heaviest first, each to the shard with the least measured time
# so far (tests/Integration.Tests/shard-weights.txt; a class missing there weighs 5). Shards 1..count-1 run their own
# classes; the last runs every class the others do not, so a class the plan cannot see still runs, in the last shard.
# Needs a Release build (dotnet build build.proj -c Release); INTEGRATION_TESTS_HOST names another built test host.
# Usage: bash .github/scripts/integration-shard.sh plan <count>                       (prints "<shard> <class>" lines)
#        bash .github/scripts/integration-shard.sh run <shard> <count> <coverage directory>
set -euo pipefail

cd "$(dirname "$0")/../.."
project=tests/Integration.Tests/Integration.Tests.csproj
weights=tests/Integration.Tests/shard-weights.txt
host="${INTEGRATION_TESTS_HOST:-$(find tests/Integration.Tests/bin/Release -maxdepth 2 -type f -name Integration.Tests | head -n 1)}"

usage() {
  echo "Usage: $0 plan <count> | run <shard> <count> <coverage directory>; the shard is 1..count." >&2
  exit 2
}

is_number() { [[ "$1" =~ ^[1-9][0-9]*$ ]]; }

plan() {
  local count="$1"
  if [ -z "$host" ] || [ ! -x "$host" ]; then
    echo "No built test host for $project; build it first (dotnet build build.proj -c Release)." >&2
    exit 1
  fi

  # Assigned first: a failing command substitution inside a pipeline would not stop the script.
  local classes
  classes="$("$host" -list classes | tr -d '\r' | grep '^SmartSolutionsLab\.')"
  awk -v count="$count" '
    NR == FNR { if ($0 !~ /^#/ && NF == 2) { weight[$2] = $1 }; next }
    { short = $0; sub(/.*\./, "", short); w = (short in weight) ? weight[short] : 5; printf "%d %s\n", w, $0 }
  ' "$weights" - <<<"$classes" | sort -k1,1nr -k2,2 | awk -v count="$count" '
    { best = 1; for (s = 2; s <= count; s++) { if (load[s] < load[best]) { best = s } }; load[best] += $1; print best, $2 }
  '
}

case "${1:-}" in
  plan)
    [ "$#" -eq 2 ] && is_number "$2" || usage
    plan "$2"
    ;;
  run)
    [ "$#" -eq 4 ] || usage
    shard="$2"
    count="$3"
    if ! is_number "$shard" || ! is_number "$count" || [ "$shard" -gt "$count" ]; then
      echo "The shard must be a number from 1 to the count; got shard '$shard' of '$count'." >&2
      exit 2
    fi

    # Without global.json's test runner, dotnet test --project fails with MSB1001 and does not say why; this names it.
    bash .github/scripts/check-test-runner.sh
    planned="$(plan "$count")"
    filters=()
    if [ "$shard" -lt "$count" ]; then
      while read -r planned_shard class; do
        if [ "$planned_shard" -eq "$shard" ]; then
          filters+=(--filter-class "$class")
        fi
      done <<<"$planned"
      # Without a filter, dotnet test would run every class of the project here, twice over with the other shards, and
      # silently; a shard below the count with nothing planned (more shards than classes) stops instead (#521).
      if [ "${#filters[@]}" -eq 0 ]; then
        echo "Integration shard $shard of $count has no test class planned; plan fewer shards than there are classes." >&2
        exit 1
      fi
    else
      while read -r planned_shard class; do
        if [ "$planned_shard" -ne "$count" ]; then
          filters+=(--filter-not-class "$class")
        fi
      done <<<"$planned"
    fi

    echo "Integration shard $shard of $count: ${#filters[@]} filters." >&2
    mkdir -p "$4"
    dotnet test --project "$project" -c Release --no-build \
      --coverage --coverage-output-format cobertura --coverage-output "$(cd "$4" && pwd)/Integration.Tests-$shard.cobertura.xml" \
      "${filters[@]}"
    ;;
  *)
    usage
    ;;
esac

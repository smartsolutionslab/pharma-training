#!/usr/bin/env bash
# Runs the test projects with code coverage, then the coverage gate: each module's Domain and Application, and the
# Kernel, keep the line coverage tests/coverage.props sets (docs/adr). Needs a Release build (dotnet build build.proj
# -c Release). Run with no arguments, it runs every test project and the gate, as before every push.
# The CI splits the work (#519): its unit job runs every project but Integration.Tests and keeps the reports
# (--reports <directory> --no-gate --skip tests/Integration.Tests/Integration.Tests.csproj), integration-shard.sh runs
# Integration.Tests in shards, and the backend job runs the gate over all of their reports.
# Usage: bash .github/scripts/test.sh [--reports <directory>] [--no-gate] [--skip <test project>]... [test project ...]
#        (default: every *.Tests.csproj under tests/)
set -euo pipefail

cd "$(dirname "$0")/../.."
# Without global.json's test runner, dotnet test --project fails with MSB1001 and does not say why; this names it.
bash .github/scripts/check-test-runner.sh

reports=""
gate=true
skipped=()
while [ "$#" -gt 0 ]; do
  case "$1" in
    --reports) reports="$2"; shift 2 ;;
    --no-gate) gate=false; shift ;;
    --skip) skipped+=("$2"); shift 2 ;;
    *) break ;;
  esac
done

if [ -n "$reports" ]; then
  mkdir -p "$reports"
  work="$(cd "$reports" && pwd)"
else
  work="$(mktemp -d)"
  trap 'rm -rf "$work"' EXIT
fi

if [ "$#" -eq 0 ]; then
  # Assigned first: a failing command substitution inside set -- would not stop the script.
  projects="$(find tests -name '*.Tests.csproj' -not -path '*/bin/*' -not -path '*/obj/*' | sort)"
  # shellcheck disable=SC2086 # one project per word; project paths have no spaces
  set -- $projects
fi

for project in "$@"; do
  for skip in "${skipped[@]+"${skipped[@]}"}"; do
    if [ "$project" = "$skip" ]; then
      continue 2
    fi
  done

  dotnet test --project "$project" -c Release --no-build \
    --coverage --coverage-output-format cobertura --coverage-output "$work/$(basename "$project" .csproj).cobertura.xml"
done

if [ "$gate" = true ]; then
  dotnet msbuild .github/scripts/coverage-gate.proj -nologo -p:CoverageDirectory="$work"
fi

#!/usr/bin/env bash
# Writes Wolverine's handler code for every host that runs Wolverine into its Internal/Generated, which is committed:
# outside development a host runs that code and compiles nothing at startup (TypeLoadMode.Static, see docs/adr).
# Run it after adding, renaming, removing or changing a handler or a consumer: bash .github/scripts/codegen.sh
# CI checks instead of writing: bash .github/scripts/codegen.sh --verify-no-changes fails when the committed code is
# missing or stale.
set -euo pipefail

cd "$(dirname "$0")/../.."
verify=false
if [[ "${1:-}" == --verify-no-changes ]]; then
  verify=true
fi

# Before the first module there is no service host: with nullglob the pattern then names nothing, not itself.
shopt -s nullglob
hosts=(src/Services/*/Host)
shopt -u nullglob
if [[ ${#hosts[@]} -eq 0 ]]; then
  echo "No host runs Wolverine yet; add a module first (fabric add-module <name>)."
  exit 0
fi

# Writing the code builds each host's services without starting it: it connects to nothing, so these only need to be
# present. Aspire gives the running hosts the real ones.
export ConnectionStrings__database="Host=localhost;Database=codegen;Username=codegen"
# The emulator's form, the only connection string with a key the hosts accept (docs/adr/0053); nothing connects to it.
export ConnectionStrings__messaging="Endpoint=sb://localhost;SharedAccessKeyName=codegen;SharedAccessKey=codegen;UseDevelopmentEmulator=true;"
export Messaging__Queue=codegen Messaging__Subscription=codegen Messaging__ConsumerGroup=codegen
export Authentication__Authority="https://localhost/realms/unused"

# Runs a command without its output, unless it fails: then what it wrote, a compiler's errors among it, is shown.
quietly() {
  local output
  if ! output="$("$@" 2>&1)"; then
    echo "$output" >&2
    echo "Failed: $*" >&2
    return 1
  fi
}

generated=()
for host in "${hosts[@]}"; do
  # The committed code names the handlers it was written for; a renamed or removed one would no longer compile, so the
  # host is built again without it, then writes the code of the handlers it has now.
  rm -rf "$host/Internal/Generated"
  quietly dotnet build "$host" -c Release --nologo -v quiet
  quietly dotnet run --project "$host" -c Release --no-build --no-launch-profile -- codegen write
  generated+=("$host/Internal/Generated")
done

if $verify; then
  changes="$(git status --porcelain --untracked-files=all -- "${generated[@]}")"
  if [[ -n $changes ]]; then
    echo "Wolverine's generated code is missing or stale in ${generated[*]}:" >&2
    echo "$changes" >&2
    echo "Run bash .github/scripts/codegen.sh and commit what it writes." >&2
    exit 1
  fi
fi

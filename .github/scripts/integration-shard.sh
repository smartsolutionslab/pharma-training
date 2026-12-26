#!/usr/bin/env bash
# Runs one of the CI's parallel shards of tests/Integration.Tests, with code coverage for the gate (#519), and says
# which classes a change needs and in how many shards (#784, docs/adr/0066). One shard would take most of the backend
# job's limit; each shard starts the application once, in its own runner.
# Shards are planned from the classes the test host lists, heaviest first, each to the shard with the least measured
# time so far (tests/Integration.Tests/shard-weights.txt; a class missing there weighs 5). In a full run, shards
# 1..count-1 run their own classes and the last runs every class the others do not, so a class the plan cannot see still
# runs, in the last shard. With a selection, every shard runs its own planned classes and nothing else.
# A selection is full, the default, or {"modules":["Learning"],"classes":["HostTests"]}: the classes whose trait names
# one of the modules or, with any module, All, and the classes named.
# plan and run need a Release build (dotnet build build.proj -c Release); INTEGRATION_TESTS_HOST names another built
# test host. select needs none: CI's changes job runs it on affected.sh's output and reads the traits in the sources, so
# a trait stands on a line of its own. It prints three lines for $GITHUB_OUTPUT, and on stderr every class it selects:
#   integration=true|false                         whether any class runs
#   integration-shards=[1,2]                       one shard per 500 measured seconds, 1 to 4; [] when no class runs
#   integration-selection=full|{"modules":...}     what plan and run take
# A test source affected.sh lists that holds no test (a helper such as ErrorCodeCatalog.cs) selects the classes that use
# it; one that no class uses selects every class. select fails, printing nothing on stdout, on a class without a trait,
# or with one that names no module: no change could be known to need it.
# Usage: bash .github/scripts/integration-shard.sh select <file with affected.sh's output>
#        bash .github/scripts/integration-shard.sh plan <count> [<selection>]          (prints "<shard> <class>" lines)
#        bash .github/scripts/integration-shard.sh run <shard> <count> <coverage directory> [<selection>]
set -euo pipefail

cd "$(dirname "$0")/../.."
project=tests/Integration.Tests/Integration.Tests.csproj
sources=tests/Integration.Tests
weights=tests/Integration.Tests/shard-weights.txt
# A full run's 1374 measured seconds make three shards, Organisation's classes two, any other module's one.
seconds_per_shard=500
most_shards=4

usage() {
  echo "Usage: $0 select <affected.sh output> | plan <count> [<selection>] | run <shard> <count> <coverage directory> [<selection>]; the shard is 1..count." >&2
  exit 2
}

fail() {
  echo "integration-shard.sh: $*" >&2
  exit 1
}

is_number() { [[ "$1" =~ ^[1-9][0-9]*$ ]]; }

# Each class read from stdin with its measured seconds before it.
weigh() {
  awk '
    NR == FNR { if ($0 !~ /^#/ && NF == 2) { weight[$2] = $1 }; next }
    { short = $0; sub(/.*\./, "", short); w = (short in weight) ? weight[short] : 5; printf "%d %s\n", w, $0 }
  ' "$weights" -
}

# The test host's classes, narrowed by the trait filters given, if any. None is no failure here.
host_classes() {
  local listed
  listed="$("$host" -list classes "$@" | tr -d '\r')" || fail "$host could not list its classes."
  grep '^SmartSolutionsLab\.' <<<"$listed" || true
}

# The classes the test host lists for a selection. Bash clears errexit inside a command substitution, where run calls
# this, so each step that can fail says so itself.
selected_classes() {
  local selection="$1" names name every found traits=()
  if [ "$selection" = full ]; then
    host_classes
    return
  fi

  jq -e '(.modules | type) == "array" and (.classes | type) == "array"' <<<"$selection" > /dev/null 2>&1 \
    || fail "the selection is neither full nor {\"modules\":[...],\"classes\":[...]}: $selection"
  names="$(jq -r '.modules[]' <<<"$selection")" || fail "jq could not read the selection's modules."
  if [ -n "$names" ]; then
    traits=(-trait Module=All)
    while IFS= read -r name; do
      traits+=(-trait "Module=$name")
    done <<<"$names"
    # Several -trait filters match a class that has any of them.
    host_classes "${traits[@]}" || exit 1
  fi

  names="$(jq -r '.classes[]' <<<"$selection")" || fail "jq could not read the selection's classes."
  if [ -n "$names" ]; then
    every="$(host_classes)" || exit 1
    while IFS= read -r name; do
      found="$(awk -v name="$name" '{ short = $0; sub(/.*\./, "", short) } short == name' <<<"$every")"
      [ -n "$found" ] || fail "the test host lists no class $name, which the selection names."
      printf '%s\n' "$found"
    done <<<"$names"
  fi
}

plan() {
  local count="$1" selection="$2"
  # Looked up here, not above: select runs where nothing is built, and find fails on the missing directory.
  host="${INTEGRATION_TESTS_HOST:-$(find tests/Integration.Tests/bin/Release -maxdepth 2 -type f -name Integration.Tests | head -n 1)}"
  if [ -z "$host" ] || [ ! -x "$host" ]; then
    echo "No built test host for $project; build it first (dotnet build build.proj -c Release)." >&2
    exit 1
  fi

  local classes
  classes="$(selected_classes "$selection")" || exit 1
  [ -n "$classes" ] || fail "the test host lists no class for the selection $selection."
  sort -u <<<"$classes" | weigh | sort -k1,1nr -k2,2 | awk -v count="$count" '
    { best = 1; for (s = 2; s <= count; s++) { if (load[s] < load[best]) { best = s } }; load[best] += $1; print best, $2 }
  '
}

# The names of the test classes in the sources: one class per file, named after it.
source_classes() {
  local file
  for file in "$sources"/*.cs; do
    if grep -qE '^[[:space:]]*\[(Fact|Theory)' "$file"; then
      basename "$file" .cs
    fi
  done
}

# The test classes a source file stands for: itself, or, for one that holds no test, every class that uses it, through
# other helpers too.
classes_of() {
  local names="$1" seen=" " name file user
  while [ -n "$names" ]; do
    name="${names%%$'\n'*}"
    case "$names" in
      *$'\n'*) names="${names#*$'\n'}" ;;
      *) names="" ;;
    esac
    case "$seen" in *" $name "*) continue ;; esac
    seen="$seen$name "
    if grep -qxF -- "$name" <<<"$every_class"; then
      printf '%s\n' "$name"
      continue
    fi
    for file in "$sources"/*.cs; do
      user="$(basename "$file" .cs)"
      if [ "$user" != "$name" ] && grep -qwF -- "$name" "$file"; then
        names="$user${names:+$'\n'$names}"
      fi
    done
  done
}

# A line of affected.sh's output, by its key.
output_of() {
  local line
  line="$(grep "^$1=" "$2")" || fail "$2 holds no line $1=; it is not affected.sh's output."
  printf '%s' "${line#*=}"
}

# Prints only once all of it is known, so a failure leaves nothing on stdout. Never call it in a command substitution,
# which clears errexit.
select_classes() {
  local affected="$1" scope backend modules classes doc_tests every_class
  local names name traits untagged unknown found mapped="" unplaced=false
  local selected="" selection=full count=0 weight=0 weighed="" seconds shards
  [ -f "$affected" ] || fail "no file $affected."
  scope="$(output_of scope "$affected")"
  backend="$(output_of backend "$affected")"
  modules="$(output_of modules "$affected")"
  classes="$(output_of integration-classes "$affected")"
  doc_tests="$(output_of doc-tests "$affected")"
  every_class="$(source_classes)"

  case "$scope" in
    full) selected="$every_class" ;;
    none | partial)
      case "$backend" in
        true)
          traits="$(grep -HoE '^\[Trait\("(Module|Scope)", "[^"]*"\)\]' "$sources"/*.cs \
            | sed -E 's|^.*/([^/]+)\.cs:\[Trait\("([A-Za-z]+)", "([^"]*)"\)\]$|\1 \2=\3|')" || traits=""
          untagged="$(comm -23 <(sort -u <<<"$every_class") <(cut -d ' ' -f 1 <<<"$traits" | sort -u))"
          [ -z "$untagged" ] || fail "no trait says which change can alter $(tr '\n' ' ' <<<"$untagged")(AGENTS.md, CI scope)."
          unknown="$(awk '
            NR == FNR { known["Module=" $0]; next }
            { trait = $0; sub(/^[^ ]+ /, "", trait) }
            trait != "Module=All" && trait != "Scope=Platform" && !(trait in known)
          ' <(find src/Modules -mindepth 1 -maxdepth 1 -type d | sed 's|.*/||') - <<<"$traits")"
          [ -z "$unknown" ] || fail "no module of src/Modules, All or Platform is named by $(tr '\n' ';' <<<"$unknown") so no change would select it (AGENTS.md, CI scope)."

          names="$(jq -r '.[]' <<<"$modules")" || fail "modules is no JSON list: $modules"
          if [ -n "$names" ]; then
            while IFS= read -r name; do
              selected="$selected$(awk -v trait="Module=$name" '$2 == trait || $2 == "Module=All" { print $1 }' <<<"$traits")"$'\n'
            done <<<"$names"
            [ -n "${selected//$'\n'/}" ] || fail "no class has a trait for $modules."
          fi

          # affected.sh lists changed classes by name and the tests that read a changed document by path; the paths of
          # other test projects are the unit job's.
          names="$(jq -r '.[]' <<<"$classes" && jq -r --arg sources "$sources/" \
            '.[] | select(startswith($sources)) | ltrimstr($sources) | rtrimstr(".cs")' <<<"$doc_tests")" \
            || fail "integration-classes or doc-tests is no JSON list: $classes $doc_tests"
          if [ -n "$names" ]; then
            while IFS= read -r name; do
              found="$(classes_of "$name")"
              if [ -z "$found" ]; then
                echo "integration-shard.sh: no class uses $sources/$name, so every class runs." >&2
                unplaced=true
              fi
              mapped="$mapped$found"$'\n'
            done <<<"$names"
          fi
          names="$(sort -u <<<"$mapped" | sed '/^$/d')"
          selected="$selected$names"
          selection="$(jq -cn --argjson modules "$modules" --arg classes "$names" \
            '{modules: $modules, classes: ($classes | split("\n") | map(select(. != "")))}')"
          if [ "$unplaced" = true ]; then
            selected="$every_class"
            selection=full
          fi
          ;;
        false) selection='{"modules":[],"classes":[]}' ;;
        *) fail "backend is '$backend', neither true nor false." ;;
      esac
      ;;
    *) fail "scope is '$scope', none of none, partial and full." ;;
  esac

  selected="$(sort -u <<<"$selected" | sed '/^$/d')"
  if [ -z "$selected" ]; then
    [ "$scope" != full ] || fail "$sources holds no test class."
    echo "integration-shard.sh: no integration test class runs." >&2
    printf '%s\n' integration=false 'integration-shards=[]' "integration-selection=$selection"
    return
  fi

  weighed="$(weigh <<<"$selected")"
  while read -r seconds name; do
    weight=$((weight + seconds))
    count=$((count + 1))
    echo "integration-shard.sh: selected $name ($seconds s)" >&2
  done <<<"$weighed"
  shards=$(((weight + seconds_per_shard - 1) / seconds_per_shard))
  [ "$shards" -le "$most_shards" ] || shards="$most_shards"
  [ "$shards" -le "$count" ] || shards="$count"
  echo "integration-shard.sh: $count classes, $weight s, $shards shard(s)." >&2
  printf '%s\n' integration=true "integration-shards=$(jq -cn --argjson count "$shards" '[range(1; $count + 1)]')" "integration-selection=$selection"
}

case "${1:-}" in
  select)
    [ "$#" -eq 2 ] || usage
    select_classes "$2"
    ;;
  plan)
    [ "$#" -ge 2 ] && [ "$#" -le 3 ] && is_number "$2" || usage
    plan "$2" "${3-full}"
    ;;
  run)
    [ "$#" -ge 4 ] && [ "$#" -le 5 ] || usage
    shard="$2"
    count="$3"
    selection="${5-full}"
    if ! is_number "$shard" || ! is_number "$count" || [ "$shard" -gt "$count" ]; then
      echo "The shard must be a number from 1 to the count; got shard '$shard' of '$count'." >&2
      exit 2
    fi

    # Without global.json's test runner, dotnet test --project fails with MSB1001 and does not say why; this names it.
    bash .github/scripts/check-test-runner.sh
    planned="$(plan "$count" "$selection")"
    filters=()
    if [ "$shard" -lt "$count" ] || [ "$selection" != full ]; then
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

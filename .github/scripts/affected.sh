#!/usr/bin/env bash
# What a change affects, so a CI run builds and tests only that (#782, docs/adr/0066). It is built ahead of
# software-fabric#980, under the name and path that issue gives it (U6 in docs/adr/0066), and the generated version
# replaces it; until then it is the project's own.
#
# Given a base, it diffs <base> and HEAD and sorts every changed path into the table below. On a pull request's merge
# ref the base is HEAD^1, the base branch as GitHub merged it, so the diff is the pull request's own change and none of
# the commits the base branch gained meanwhile. Given --full, it selects everything. It reads the repository it is run
# in, not the one it is stored in.
#
# It prints eight key=value lines on stdout, for the step to append to $GITHUB_OUTPUT:
#   scope=none|partial|full
#   backend=true|false          the .NET build and tests (unit, integration)
#   web=true|false              the web app's build, lint and tests, and web/Dockerfile
#   e2e=true|false              the end-to-end tests
#   modules=[...]               modules, as named under src/Modules
#   integration-classes=[...]   Integration.Tests classes, by name
#   e2e-specs=[...]             end-to-end specs, by path
#   doc-tests=[...]             test sources that read a changed file of rows 7 to 9, by path
# A list is compact JSON on one line, sorted and without duplicates, and names only files at HEAD: a test filter that
# matches nothing fails. A full run sets every flag, lists every module at HEAD and leaves the other lists empty, so a
# consumer reads scope first. On stderr it names every changed path and what it selects.
#
# The first row that matches a path decides; M is a directory of src/Modules at HEAD, never a name listed here:
#    0  a path with a control character         full: every job runs
#    1  src/Modules/M/...                        backend, e2e, modules += M
#    2  src/Services/M/...                       backend, e2e, modules += M
#    3  tests/Modules/M.Tests/...                backend, modules += M
#    4  tests/Integration.Tests/<Name>Tests.cs   backend, integration-classes += <Name>Tests
#    5  web/app/src/modules/<m>/...              web, e2e, modules += M, where <m> is M ignoring case and '-'
#    6  web/app/e2e/<name>.spec.ts               web, e2e, e2e-specs += that spec
#    7  web/app/openapi.json                     web, and what its readers run, doc-tests += them
#    8  any other path under web/                web, e2e, e2e-specs += every spec in web/app/e2e, and what its readers
#                                                run, doc-tests += them
#    9  *.md at the root or under docs/          what its readers run, doc-tests += them
#   10  anything else                            full: every job runs
# Rows 7 to 9 hold no code a build compiles, but a test may read them. A test source (a file under tests/, a
# web/**/*.test.ts or web/**/*.spec.ts) reads a file when it holds the file's name between quotes ("name", 'name' or
# `name`) or after a / and before a quote (".../name"). A mention anywhere else, in a comment or a message, is not a
# read. A reader under tests/ sets backend, an end-to-end spec sets e2e and joins e2e-specs, any other web test sets
# web; these add to the row's own. A path no row knows makes the run full, so a new kind of path is safe until it has a
# row here and a case in tests/Integration.Tests/AffectedScopeTests.cs.
#
# CI runs the base branch's copy of this script (docs/adr/0066), so a pull request cannot narrow its own scope: a change
# here takes effect for the pull requests after it is merged.
#
# Usage: bash .github/scripts/affected.sh <base-ref>
#        bash .github/scripts/affected.sh --full
# Exits 0 with the eight lines, 1 when git fails (no repository, a base that is not a commit), and 2 for any other
# arguments; it prints nothing on stdout unless it succeeds. Runs on bash 3.2 (macOS) as on GNU bash.
set -euo pipefail

# Bytes, not characters, whatever the caller's locale: [[:cntrl:]] is then exactly ASCII's control characters, and
# printf %q escapes every byte that is not printable ASCII.
export LC_ALL=C

usage() {
  {
    echo "Usage: bash .github/scripts/affected.sh <base-ref>"
    echo "       bash .github/scripts/affected.sh --full"
  } >&2
  exit 2
}

fail() {
  echo "affected.sh: $*" >&2
  exit 1
}

# A value as stderr shows it. A file name reaches the job's log, where a line that starts with '::' is a workflow
# command, so a name is printed the way printf %q writes it: a plain path as it is, one with a space or a byte that is
# not printable ASCII escaped, never with a raw control character.
q() {
  printf '%q' "$1"
}

# One line per changed path: what it selects. Every value in $2 is already written with q.
note() {
  echo "affected.sh: $(q "$1"): $2" >&2
}

[ "$#" -eq 1 ] || usage
case "$1" in
  --full) base="" ;;
  "" | -*) usage ;;
  *) base="$1" ;;
esac

# Assigned first: a failing command substitution inside cd would not stop the script.
top="$(git rev-parse --show-toplevel)" || fail "$(q "$PWD") is not inside a git work tree."
cd "$top"

work="$(mktemp -d "${TMPDIR:-/tmp}/affected.XXXXXX")"
trap 'rm -rf "$work"' EXIT

# The modules at HEAD, and their names in lower case without '-', as the web app's module folders spell them.
modules=()
folded=()
git ls-tree -z -d --name-only HEAD src/Modules/ > "$work/modules" || fail "git could not list src/Modules at HEAD."
while IFS= read -r -d '' directory; do
  name="${directory##*/}"
  lower="$(printf '%s' "$name" | tr '[:upper:]' '[:lower:]')"
  modules+=("$name")
  folded+=("${lower//-/}")
done < "$work/modules"

full=false
full_because=""
backend=false
web=false
e2e=false
every_spec=false
selected=()
classes=()
specs=()
doc_tests=()

is_module() {
  local module
  for module in "${modules[@]+"${modules[@]}"}"; do
    if [ "$module" = "$1" ]; then
      return 0
    fi
  done
  return 1
}

# Sets page_module to the module whose name is $1 ignoring case and '-'.
page_module=""
find_page_module() {
  local lower wanted index=0
  lower="$(printf '%s' "$1" | tr '[:upper:]' '[:lower:]')"
  wanted="${lower//-/}"
  while [ "$index" -lt "${#folded[@]}" ]; do
    if [ "${folded[$index]}" = "$wanted" ]; then
      page_module="${modules[$index]}"
      return 0
    fi
    index=$((index + 1))
  done
  return 1
}

at_head() {
  git cat-file -e "HEAD:$1" 2> /dev/null
}

select_full() {
  full=true
  if [ -z "$full_because" ]; then
    full_because="$1"
  fi
  note "$1" "full ($2)"
}

# Rows 7 to 9: the test sources at HEAD that read the file, and what they run, added to the row's own selection. Sets
# readers to what they select, for the path's line on stderr, or to nothing when no test reads the file.
readers=""
select_readers() {
  local name="${1##*/}" status=0 reader
  readers=""
  git grep -l -z -F --no-color \
    -e "\"$name\"" -e "'$name'" -e "\`$name\`" -e "/$name\"" -e "/$name'" -e "/$name\`" \
    HEAD -- tests/ 'web/*.test.ts' 'web/*.spec.ts' > "$work/readers" || status=$?
  # 1 is git grep finding nothing.
  [ "$status" -le 1 ] || fail "git grep could not search the test sources for $(q "$name")."
  while IFS= read -r -d '' reader; do
    reader="${reader#HEAD:}"
    case "$reader" in
      tests/*)
        backend=true
        readers="$readers${readers:+, }backend for $(q "$reader")"
        ;;
      web/app/e2e/*.spec.ts)
        e2e=true
        specs+=("$reader")
        readers="$readers${readers:+, }e2e for $(q "$reader")"
        ;;
      *)
        web=true
        readers="$readers${readers:+, }web for $(q "$reader")"
        ;;
    esac
    doc_tests+=("$reader")
  done < "$work/readers"
}

# Row 8: the web app's own code, its build and its end-to-end helpers reach every page; a test may read the file too.
web_app() {
  web=true
  e2e=true
  every_spec=true
  select_readers "$1"
  note "$1" "web, e2e, every end-to-end spec${readers:+, and }$readers"
}

classify() {
  local path="$1" rest first module
  case "$path" in
    # Row 0, before any other: such a name could break the log's lines, and no row is written for it.
    *[[:cntrl:]]*)
      select_full "$path" "a control character in its name"
      ;;
    src/Modules/*/* | src/Services/*/*)
      rest="${path#src/*/}"
      module="${rest%%/*}"
      if ! is_module "$module"; then
        select_full "$path" "no module $(q "$module") at HEAD"
        return
      fi
      backend=true
      e2e=true
      selected+=("$module")
      note "$path" "backend, e2e, module $(q "$module")"
      ;;
    tests/Modules/*/*)
      rest="${path#tests/Modules/}"
      first="${rest%%/*}"
      module="${first%.Tests}"
      if [ "$module" = "$first" ] || ! is_module "$module"; then
        select_full "$path" "no module's unit tests at HEAD"
        return
      fi
      backend=true
      selected+=("$module")
      note "$path" "backend, module $(q "$module") (its tests)"
      ;;
    tests/Integration.Tests/*Tests.cs)
      rest="${path#tests/Integration.Tests/}"
      case "$rest" in
        */*)
          select_full "$path" "shared by the integration tests"
          return
          ;;
      esac
      backend=true
      if at_head "$path"; then
        classes+=("${rest%.cs}")
        note "$path" "backend, integration class $(q "${rest%.cs}")"
      else
        note "$path" "backend (gone at HEAD, so no class is listed)"
      fi
      ;;
    web/app/src/modules/*/*)
      rest="${path#web/app/src/modules/}"
      if ! find_page_module "${rest%%/*}"; then
        web_app "$path"
        return
      fi
      web=true
      e2e=true
      selected+=("$page_module")
      note "$path" "web, e2e, module $(q "$page_module") (its pages)"
      ;;
    web/app/e2e/*.spec.ts)
      rest="${path#web/app/e2e/}"
      case "$rest" in
        */*)
          web_app "$path"
          return
          ;;
      esac
      # frontend lints, formats and type-checks the specs, and checks their tags.
      web=true
      e2e=true
      if at_head "$path"; then
        specs+=("$path")
        note "$path" "web, e2e, this spec"
      else
        note "$path" "web, e2e (gone at HEAD, so no spec is listed)"
      fi
      ;;
    web/app/openapi.json)
      web=true
      select_readers "$path"
      note "$path" "web${readers:+, and }$readers"
      ;;
    web/*)
      web_app "$path"
      ;;
    docs/*.md)
      select_readers "$path"
      note "$path" "${readers:-nothing (no test reads it)}"
      ;;
    */*)
      select_full "$path" "shared, or no row of the scope table knows it"
      ;;
    *.md)
      select_readers "$path"
      note "$path" "${readers:-nothing (no test reads it)}"
      ;;
    *)
      select_full "$path" "shared, or no row of the scope table knows it"
      ;;
  esac
}

changed=0
if [ -z "$base" ]; then
  full=true
  full_because="--full"
else
  git rev-parse --verify --quiet "$base^{commit}" > /dev/null \
    || fail "$(q "$base") is not a commit here. On a pull request the base is HEAD^1, the merge ref's first parent, which actions/checkout fetches only with fetch-depth: 2."
  # --no-renames lists a rename as its old path and its new one, so both count.
  git -c core.quotePath=false diff --no-color --name-only --no-renames -z "$base" HEAD > "$work/changed" \
    || fail "git could not diff $(q "$base") and HEAD."
  while IFS= read -r -d '' path; do
    changed=$((changed + 1))
    classify "$path"
  done < "$work/changed"
fi

if [ "$full" = false ] && [ "$every_spec" = true ]; then
  git ls-tree -z --name-only HEAD web/app/e2e/ > "$work/specs" || fail "git could not list web/app/e2e at HEAD."
  while IFS= read -r -d '' spec; do
    case "$spec" in
      web/app/e2e/*.spec.ts) specs+=("$spec") ;;
    esac
  done < "$work/specs"
fi

if [ "$full" = true ]; then
  scope=full
  backend=true
  web=true
  e2e=true
  selected=("${modules[@]+"${modules[@]}"}")
  classes=()
  specs=()
  doc_tests=()
  echo "affected.sh: scope=full: $(q "$full_because") runs every job." >&2
elif [ "$backend" = true ] || [ "$web" = true ] || [ "$e2e" = true ]; then
  scope=partial
  echo "affected.sh: scope=partial: $changed changed path(s)." >&2
else
  scope=none
  echo "affected.sh: scope=none: none of $changed changed path(s) needs a job." >&2
fi

# A list as compact JSON, sorted by code point (the C locale's order) and without duplicates. After --, jq takes every
# argument as a value, so a name that starts with '-' is not read as one of its options.
json() {
  jq -cn '$ARGS.positional | unique' --args -- "$@"
}

# All computed before anything is printed, so a failure leaves stdout empty.
modules_json="$(json "${selected[@]+"${selected[@]}"}")" || fail "jq could not write the modules."
classes_json="$(json "${classes[@]+"${classes[@]}"}")" || fail "jq could not write the integration classes."
specs_json="$(json "${specs[@]+"${specs[@]}"}")" || fail "jq could not write the end-to-end specs."
doc_tests_json="$(json "${doc_tests[@]+"${doc_tests[@]}"}")" || fail "jq could not write doc-tests."

printf '%s\n' \
  "scope=$scope" \
  "backend=$backend" \
  "web=$web" \
  "e2e=$e2e" \
  "modules=$modules_json" \
  "integration-classes=$classes_json" \
  "e2e-specs=$specs_json" \
  "doc-tests=$doc_tests_json"

#!/usr/bin/env bash
# Keeps agent:claimed and the board's Status and Executor in line with each claim's branch (board protocol,
# docs/adr/0060). Run on a schedule.
# The branch agent/<issue> is the only lock: active (its last commit is not a release), parked (it is), or gone. Labels
# and board fields have no compare-and-swap, so a stale or failed write, a crash or a racing writer can leave them
# disagreeing with it. Every run derives them again from the branch, for every open issue that has a branch, the label,
# or Claimed or Blocked on the board, from reads of that issue taken just before it writes; it writes only what differs
# and only what the scripts own, then reads the branch again and derives again if it moved. Whatever a run leaves, the
# next run that finds the branch standing still derives the same values.
# The lease is the one transition left: a branch without a push for longer than the lease, and without an open pull
# request, is parked at the head whose age was checked, then derived as parked.
# A closed issue is closed.sh's, and the janitor's last pass only backs it up: GitHub does not start every closed.sh run
# (#570, #635), so the pass runs closed.sh's cleanup (board_clear_closed, lib.sh) on every closed issue still labelled.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

now="$(board_now)"
lease=$((BOARD_LEASE_HOURS * 3600))
failed=false

# The board, read once per run. It decides only whether to look at an issue (class 3 of the candidates) and whether its
# fields need a fresh read; every write is decided from a read of that issue taken just before it (#632, gap 3).
# A board that cannot be read (no BOARD_TOKEN, an outage) stops the field writes alone: the labels and comments are still
# derived from the branches, so next.sh does not skip an ended claim for as long as the board is broken (#656).
snapshot=""
fields_readable=true
if board_project_configured && ! snapshot="$(board_items)"; then
  echo "Reading the board failed (above): no field was written, and issues shown as Claimed or Blocked without a branch or the label were not checked. The labels were still derived from the branches." >&2
  snapshot=""
  fields_readable=false
  failed=true
fi

# The issue's item in the run's snapshot, as {id, status, executor}; nothing without a snapshot.
snapshot_fields() {
  [ -n "$snapshot" ] || return 0
  jq -c --arg url "https://github.com/$repo/issues/$1" \
    '[.items[] | select(.content.url == $url) | {id, status: (.status // ""), executor: (.executor // "")}][0]
      // {id: "", status: "", executor: ""}' <<< "$snapshot"
}

# The lock, read now: sets lock to A (active), P (parked), F (no branch, but an open pull request from agent/<issue> in
# any repository, a fork's included: the claim's work under review) or N (no claim), with branch and head. Unknown is not
# "none": a lookup that fails returns 1.
read_lock() {
  local issue="$1" pulls held
  branch="$(board_branch_for "$issue")" || return 1
  head=""
  if [ -n "$branch" ]; then
    head="$(board_fetch "$branch")" || return 1
    if board_parked "$head"; then
      lock=P
    else
      lock=A
    fi
    return 0
  fi
  pulls="$(board_pages "repos/$repo/pulls?state=open")" || return 1
  held="$(jq --arg issue "$issue" 'any(.[]; .head.ref | test("^agent/" + $issue + "(-.*)?$"))' <<< "$pulls")" || return 1
  if [ "$held" = true ]; then
    lock=F
  else
    lock=N
  fi
}

# The executors the claims of the issue named, one per line: from its claim commits reachable from the branch's head, or,
# without a branch, from the claim comments next.sh wrote. These are the only executors the janitor may write over.
claim_executors() {
  local issue="$1" at="$2" comments
  if [ -n "$at" ]; then
    board_git log --format='%(trailers:key=Agent-Executor,valueonly)' --grep="^chore(board): claim #$issue\$" "$at" | sed '/^$/d'
    return 0
  fi
  comments="$(board_pages "repos/$repo/issues/$issue/comments")" || return 1
  # Only a claim comment by someone who can push names a claim's executor: anyone who can comment could otherwise add a
  # person's own Executor to the set the janitor may clear (#660). next.sh posts as whoever runs it, so that is the test.
  # A login GitHub has no collaborator record of (an app's [bot]) answers 404: it cannot push, and a comment of its must
  # not leave the issue failed on every run (#668). Any other failed read leaves the issue to the next run.
  local login permission answer errors
  for login in $(jq -r '.[] | select((.body // "") | startswith("<!-- board:claim -->")) | .user.login // empty' <<< "$comments" | sort -u); do
    errors="$(mktemp)"
    if answer="$(gh api "repos/$repo/collaborators/$(board_uri "$login")/permission" 2> "$errors")"; then
      permission="$(jq -r .permission <<< "$answer")" || { rm -f "$errors"; return 1; }
    elif grep -q '(HTTP 404)' "$errors"; then
      permission=none
    else
      cat "$errors" >&2
      rm -f "$errors"
      return 1
    fi
    rm -f "$errors"
    case "$permission" in
      admin | maintain | write)
        jq -r --arg login "$login" '.[] | select(.user.login == $login) | .body // ""
          | select(startswith("<!-- board:claim -->")) | capture("Claimed by `(?<executor>[^`]+)`").executor' <<< "$comments"
        ;;
    esac
  done
}

# The executor of the newest claim reachable from the head; the head's own without a claim commit.
claim_executor() {
  local issue="$1" at="$2" executor
  executor="$(board_git log -1 --format='%(trailers:key=Agent-Executor,valueonly)' --grep="^chore(board): claim #$issue\$" "$at" | sed '/^$/d' | head -n1)" || return 1
  if [ -z "$executor" ]; then
    executor="$(board_executor_of "$at")" || return 1
  fi
  echo "$executor"
}

# The field writes that bring the item $4's Status $2 and Executor $3 of issue $1 to the targets (want_status, and
# executor_target: keep, clear, or set to want_executor), one per line in the order to apply them: "status <value>", "executor <value>", or "executor" to clear
# it. Only what the scripts own is written: a Status of none, Todo, Claimed or Blocked (In Progress, In Review, Done and
# anything else are a person's), and an Executor that is empty or one a claim of this issue named. An issue not on the
# board is put there only by a claim, as next.sh does: an ended claim without an item needs none.
# An ended claim's Status goes last: it may be all that keeps the issue a candidate (no branch, no label, Claimed), so a
# run that stops after the first write leaves it Claimed, and the next run finishes the cleanup (#653 review).
field_writes() {
  local issue="$1" status="$2" executor="$3" item="$4" status_write="" executor_write
  if [ -z "$item" ] && [ "$want_status" != Claimed ]; then
    return 0
  fi
  case "$status" in
    "" | Todo | Claimed | Blocked)
      if [ "$status" != "$want_status" ]; then
        status_write="status $want_status"
      fi
      ;;
  esac
  executor_write="$(executor_write "$issue" "$executor")" || return 1
  if [ "$want_status" = Claimed ]; then
    printf '%s\n' "$status_write" "$executor_write" | sed '/^$/d'
  else
    printf '%s\n' "$executor_write" "$status_write" | sed '/^$/d'
  fi
  return 0
}

# The Executor write field_writes needs for Executor $2 of issue $1, or nothing.
executor_write() {
  local issue="$1" executor="$2" owned
  case "$executor_target" in
    keep) ;;
    clear)
      if [ -n "$executor" ]; then
        owned="$(claim_executors "$issue" "$head")" || return 1
        if grep -qxF -- "$executor" <<< "$owned"; then
          echo "executor"
        fi
      fi
      ;;
    set)
      if [ "$executor" != "$want_executor" ]; then
        if [ -z "$executor" ]; then
          echo "executor $want_executor"
        else
          owned="$(claim_executors "$issue" "$head")" || return 1
          if grep -qxF -- "$executor" <<< "$owned"; then
            echo "executor $want_executor"
          fi
        fi
      fi
      ;;
  esac
  return 0
}

# Applies field_writes' lines to the issue's item. Stops at the first write that fails.
apply_writes() {
  local issue="$1" item="$2" writes="$3" field value
  while read -r field value; do
    [ -n "$field" ] || continue
    if [ "$field" = status ]; then
      board_status "$issue" "$value" "$item" || return 1
    else
      board_executor "$issue" "$value" "$item" || return 1
    fi
    wrote=true
  done <<< "$writes"
}

# Derives the issue's label and fields from its lock. Returns 0 when settled, 1 when it left the issue to the next run (a
# read or write failed, or the branch kept moving), never ending the run.
reconcile() {
  local issue="$1" round issue_state escalated labelled assigned want_label want_status want_executor executor_target
  local writes known state item status executor pulls outcome lapsed=false lapsed_branch="" freed=false
  local before_branch before_head before_lock wrote fields_failed
  for round in 1 2 3; do
    fields_failed=false
    read_lock "$issue" || return 1
    [ "$lock" != F ] || return 0
    issue_state="$(board_issue "$issue")" || return 1
    # A closed issue is closed.sh's (the last pass below backs it up). An issue with a person assigned is that person's, without exception (AGENTS.md):
    # neither its branch, nor its label, nor its fields are touched. escalate.sh assigns last, so an escalation that
    # stopped half-way is not assigned yet and is finished below as escalated (#653 review).
    [ "$(jq -r .state <<< "$issue_state")" = open ] || return 0
    assigned="$(jq '(.assignees // []) | length > 0' <<< "$issue_state")" || return 1
    [ "$assigned" = false ] || return 0

    # The lease: the claim is a commit too, so the branch's last commit is the last sign of life. A lapsed branch is
    # parked at the head whose age was checked, then derived as parked; a push since then means the claim lives.
    if [ "$lock" = A ] && [ $((now - $(board_git log -1 --format=%ct "$head"))) -gt "$lease" ]; then
      pulls="$(gh api "repos/$repo/pulls?state=open&head=$(board_uri "${repo%%/*}:$branch")" | jq length)" || return 1
      if [ "$pulls" -eq 0 ]; then
        outcome=0
        board_park "$issue" "The claim lapsed: no push for ${BOARD_LEASE_HOURS} h and no open pull request." "$head" || outcome=$?
        case "$outcome" in
          0)
            lapsed=true
            lapsed_branch="$branch"
            continue
            ;;
          2) continue ;;
          *) return 1 ;;
        esac
      fi
    fi

    escalated="$(jq 'any(.labels[]; .name == "agent:blocked" or (.name | startswith("needs:")))' <<< "$issue_state")" || return 1
    labelled="$(jq 'any(.labels[]; .name == "agent:claimed")' <<< "$issue_state")" || return 1

    # The targets. An active claim that is escalated is escalate.sh in flight: only the lease applies to it. A parked or
    # gone claim is over: Todo, or Blocked with its executor kept for the developer.
    if [ "$lock" = A ]; then
      if [ "$escalated" = true ]; then
        return 0
      fi
      want_label=true
      want_status=Claimed
      # The executor is a value, never an instruction: one named keep or clear is written as any other (#660).
      want_executor="$(claim_executor "$issue" "$head")" || return 1
      executor_target=set
      [ -n "$want_executor" ] || executor_target=keep
    else
      want_label=false
      if [ "$escalated" = true ]; then
        want_status=Blocked
        executor_target=keep
      else
        want_status=Todo
        executor_target=clear
      fi
    fi

    # The fields, read now; skipped when the run's snapshot shows nothing to write in the first round, and when the board
    # cannot be read: the label is still derived, and the issue left failed for its fields (#656).
    writes=""
    item=""
    if board_project_configured && [ "$fields_readable" = true ]; then
      known=""
      if [ "$round" -eq 1 ] && [ -n "$snapshot" ]; then
        known="$(snapshot_fields "$issue")" || return 1
        known="$(field_writes "$issue" "$(jq -r .status <<< "$known")" "$(jq -r .executor <<< "$known")" "$(jq -r .id <<< "$known")")" || return 1
      fi
      if [ "$round" -gt 1 ] || [ -z "$snapshot" ] || [ -n "$known" ]; then
        if state="$(board_item_state "$issue")"; then
          item="$(jq -r .id <<< "$state")"
          status="$(jq -r .status <<< "$state")"
          executor="$(jq -r .executor <<< "$state")"
          writes="$(field_writes "$issue" "$status" "$executor" "$item")" || return 1
        else
          echo "Reading #$issue's fields failed (above): its label is derived, its fields are left to the next run." >&2
          fields_failed=true
        fi
      fi
    fi

    # The label first for a claim, last for an ended one: a write that fails leaves an ended claim labelled, so it stays
    # a candidate and the next run finishes it.
    wrote=false
    if [ "$want_label" = true ]; then
      if [ "$labelled" = false ]; then
        board_add_label "$issue" agent:claimed || return 1
        wrote=true
      fi
      apply_writes "$issue" "$item" "$writes" || return 1
    else
      apply_writes "$issue" "$item" "$writes" || return 1
      if [ "$labelled" = true ]; then
        board_remove_label "$issue" agent:claimed || return 1
        wrote=true
        [ "$lock" != N ] || freed=true
      fi
    fi
    if [ "$wrote" = false ] && [ "$lapsed" = false ]; then
      [ "$fields_failed" = false ]
      return
    fi

    # Write, then check the lock: a claim, release or escalation that moved the branch meanwhile is derived again.
    before_branch="$branch"
    before_head="$head"
    before_lock="$lock"
    read_lock "$issue" || return 1
    if [ "$lock" = "$before_lock" ] && [ "$branch" = "$before_branch" ] && [ "$head" = "$before_head" ]; then
      if [ "$lapsed" = true ]; then
        if [ "$escalated" = true ]; then
          board_comment "$issue" "The claim on \`$lapsed_branch\` lapsed: no push for ${BOARD_LEASE_HOURS} h and no open pull request. The issue stays escalated; the work so far stays on the branch." || true
        else
          board_comment "$issue" "The claim on \`$lapsed_branch\` lapsed: no push for ${BOARD_LEASE_HOURS} h and no open pull request. Back to Todo; the work so far stays on the branch." || true
        fi
        echo "Returned #$issue to Todo."
      elif [ "$freed" = true ] && [ "$lock" = N ]; then
        if [ "$escalated" = false ]; then
          board_comment "$issue" "\`agent:claimed\` held nothing: \`agent/$issue\` is gone (GitHub deletes a branch once its pull request merges) and no open pull request comes from it. The branch is the lock, so the claim has ended. Back to Todo." || true
        else
          board_comment "$issue" "\`agent:claimed\` held nothing: \`agent/$issue\` is gone (GitHub deletes a branch once its pull request merges) and no open pull request comes from it. The branch is the lock, so the claim has ended; the issue stays escalated." || true
        fi
        echo "Freed #$issue: its branch is gone."
      else
        echo "Derived #$issue from \`${branch:-no branch}\`."
      fi
      [ "$fields_failed" = false ]
      return
    fi
    freed=false
  done
  echo "#$issue's branch kept moving; the next run derives it." >&2
  return 1
}

# The candidates: every open issue with a branch agent/<issue> or agent/<issue>-<slug>, the label agent:claimed, the
# Status Claimed or Blocked on the board, or any Executor on the board, whatever the item's Status: two overlapping runs
# can leave a claim's executor after the faster one freed the issue, under Todo or under a Status a person set (#653
# review). The derivation clears only an executor a claim of the issue named. A listing that fails is reported, and the
# run ends failed after the rest.
candidates=""
if heads="$(board_git ls-remote --heads origin)"; then
  candidates+="$(awk 'index($2, "refs/heads/agent/") == 1 { sub("refs/heads/agent/", "", $2); print $2 }' <<< "$heads" |
    sed -nE 's/^([0-9]+)(-.*)?$/\1/p')"$'\n'
else
  echo "Listing the branches failed (above); claims were checked from the label and the board alone." >&2
  failed=true
fi
if claimed="$(board_pages "repos/$repo/issues?state=open&labels=$(board_uri agent:claimed)")"; then
  candidates+="$(jq -r 'map(select(has("pull_request") | not)) | .[].number' <<< "$claimed")"$'\n'
else
  echo "Listing the claimed issues failed (above); claims were checked from the branches and the board alone." >&2
  failed=true
fi
if [ -n "$snapshot" ]; then
  candidates+="$(jq -r --arg prefix "https://github.com/$repo/issues/" '.items[]
    | select(((.content.url // "") | startswith($prefix))
        and (.status == "Claimed" or .status == "Blocked" or (.executor // "") != ""))
    | .content.url | ltrimstr($prefix)' <<< "$snapshot")"$'\n'
fi

for issue in $(sed -nE '/^[0-9]+$/p' <<< "$candidates" | sort -nu); do
  if ! reconcile "$issue"; then
    echo "Left #$issue to the next run: a read or a write failed (above), or its branch kept moving." >&2
    failed=true
  fi
done

# Closed issues still labelled agent:* or needs:*: closed.sh's run never started for them (#570, #635). The issues API
# filters labels with AND, so search finds them, one bounded query per state label, every page; the cleanup itself is
# closed.sh's (board_clear_closed), which re-reads each issue first and leaves one reopened meanwhile alone. A listing
# or cleanup that fails is reported and left to the next run, which lists again.
closed=""
for label in "${board_state_labels[@]}"; do
  page=1
  while :; do
    if ! answer="$(gh api -X GET search/issues -f "q=repo:$repo is:issue is:closed label:\"$label\"" -f per_page=100 -f "page=$page")" ||
      ! count="$(jq '.items | length' <<< "$answer")"; then
      echo "Listing the closed issues labelled $label failed (above); the next run lists them again." >&2
      failed=true
      break
    fi
    if [ "$(jq -r .incomplete_results <<< "$answer")" = true ]; then
      echo "The search for closed issues labelled $label came back incomplete; the next run lists them again." >&2
      failed=true
    fi
    closed+="$(jq -r '.items[].number' <<< "$answer")"$'\n'
    [ "$count" -eq 100 ] || break
    page=$((page + 1))
  done
done
for issue in $(sed -nE '/^[0-9]+$/p' <<< "$closed" | sort -nu); do
  echo "Search lists #$issue as closed with board labels: running closed.sh's cleanup."
  if ! board_clear_closed "$issue"; then
    echo "Left closed #$issue to the next run: a read or a removal failed (above)." >&2
    failed=true
  fi
done
[ "$failed" = false ] || exit 1

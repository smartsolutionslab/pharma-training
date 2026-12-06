#!/usr/bin/env bash
# Returns lapsed claims to Todo (board protocol, docs/adr). Run on a schedule.
# A claim lapses when its agent/ branch has no open pull request and no commit (the claim is one) within the lease.
# A second pass frees agent:claimed where the claim's branch is gone, which the first, starting from branches, never sees.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

now="$(board_now)"
lease=$((BOARD_LEASE_HOURS * 3600))

# The board's items, read once per run and only when a parked branch needs them: a Status read early only decides
# whether to look again; the branch is fetched afresh before anything is written.
items=""
items_read=false
read_items() {
  [ "$items_read" = false ] || return 0
  if board_project_configured; then
    items="$(gh project item-list "$BOARD_PROJECT_NUMBER" --owner "$BOARD_PROJECT_OWNER" --format json --limit 1000)" || return 1
  fi
  items_read=true
}

# The issue's Status on the board, or nothing without a board.
status_of() {
  [ -n "$items" ] || return 0
  jq -r --arg url "https://github.com/$repo/issues/$1" '[.items[] | select(.content.url == $url) | .status // empty][0] // empty' <<< "$items"
}

# The issue's Executor on the board, or nothing without a board.
executor_of() {
  [ -n "$items" ] || return 0
  jq -r --arg url "https://github.com/$repo/issues/$1" '[.items[] | select(.content.url == $url) | .executor // empty][0] // empty' <<< "$items"
}

# Mends an active claim, a branch neither parked nor lapsed, whether or not its pull request is open. A run that failed
# half-way through restoring a claim that raced it (the second pass below) can have left it without its label, in Todo or
# without an executor, and no other run would mend that, as the branch keeps both passes away. Only what a janitor can
# leave is mended: a missing label, a Status of Todo or none, an empty Executor; a Status or an Executor anyone else set,
# such as In Review, stays.
mend_claim() {
  local issue="$1" head="$2" issue_state status executor
  issue_state="$(board_issue "$issue")" || return 1
  if ! jq -e 'any(.labels[]; .name == "agent:claimed")' <<< "$issue_state" > /dev/null; then
    board_add_label "$issue" agent:claimed || return 1
  fi
  read_items || return 1
  status="$(status_of "$issue")" || return 1
  if [ -n "$items" ] && { [ -z "$status" ] || [ "$status" = Todo ]; }; then
    board_status "$issue" Claimed || return 1
  fi
  executor="$(board_executor_of "$head")"
  if [ -n "$items" ] && [ -z "$(executor_of "$issue")" ] && [ -n "$executor" ]; then
    board_executor "$issue" "$executor" || return 1
  fi
}

board_git ls-remote --heads origin | awk 'index($2, "refs/heads/agent/") == 1 { sub("refs/heads/", "", $2); print $2 }' | while read -r branch; do
  issue="${branch#agent/}"
  # A lock is agent/<issue>, or agent/<issue>-<slug> from before; anything else under agent/ is not a claim.
  [[ "$issue" =~ ^[0-9]+(-.*)?$ ]] || continue
  issue="${issue%%-*}"
  # A stray agent/ branch without an open issue is not a claim: a merged pull request leaves its branch behind.
  [ "$(board_issue "$issue" 2>/dev/null | jq -r .state)" = open ] || continue

  # Unknown is not "none": a failed lookup leaves the branch alone, as an open pull request would.
  pulls="$(gh api "repos/$repo/pulls?state=open&head=$(board_uri "${repo%%/*}:$branch")" | jq length)" || continue
  if [ "$pulls" -gt 0 ]; then
    # Under review, the claim holds whatever its age; only lost fields are mended.
    head="$(board_fetch "$branch")" || continue
    if ! board_parked "$head"; then
      mend_claim "$issue" "$head" || continue
    fi
    continue
  fi

  head="$(board_fetch "$branch")" || continue
  if board_parked "$head"; then
    # Parked, but still labelled agent:claimed: a release, escalation or lapse stopped half-way. Neither next.sh nor
    # this loop would ever take the issue again, so finish it. Parked, but shown as Claimed: the same, or a stale write
    # marked an ended claim again; labels and fields have no compare-and-swap, so only the branch is a lock and the
    # rest is repaired here. An escalation keeps its executor for the developer and shows Blocked; anything else is
    # back in Todo. A claim pushed meanwhile has moved the branch: its label goes back on, and the fields are its own.
    issue_state="$(board_issue "$issue")" || continue
    labelled=false
    if jq -e 'any(.labels[]; .name == "agent:claimed")' <<< "$issue_state" > /dev/null; then
      labelled=true
    fi
    escalated=false
    if jq -e 'any(.labels[]; .name == "agent:blocked" or (.name | startswith("needs:")))' <<< "$issue_state" > /dev/null; then
      escalated=true
    fi
    read_items || continue
    status="$(status_of "$issue")" || continue
    if [ "$labelled" = true ] || [ "$status" = Claimed ]; then
      if [ "$labelled" = true ]; then
        board_unclaim "$issue" || continue
      fi
      head="$(board_fetch "$branch")" || continue
      if ! board_parked "$head"; then
        if [ "$labelled" = true ]; then
          board_add_label "$issue" agent:claimed
        fi
        continue
      fi
      if [ "$escalated" = false ]; then
        board_status "$issue" Todo
        board_executor "$issue" ""
      elif [ "$status" = Claimed ]; then
        board_status "$issue" Blocked
      fi
      echo "Finished giving back #$issue."
    fi
    continue
  fi

  # The claim is a commit too, so the branch's last commit is the last sign of life.
  if [ $((now - $(board_git log -1 --format=%ct "$head"))) -gt "$lease" ]; then
    # Parks the head whose age was checked; a push since then means the claim is alive after all.
    board_park "$issue" "The claim lapsed: no push for ${BOARD_LEASE_HOURS} h and no open pull request." "$head" || continue
    board_unclaim "$issue"
    # A claim that took the parked branch meanwhile keeps its label and its board fields.
    head="$(board_fetch "$branch")" || continue
    if ! board_parked "$head"; then
      board_add_label "$issue" agent:claimed
      continue
    fi
    board_status "$issue" Todo
    board_executor "$issue" ""
    board_comment "$issue" "The claim on \`$branch\` lapsed: no push for ${BOARD_LEASE_HOURS} h and no open pull request. Back to Todo; the work so far stays on the branch."
    echo "Returned #$issue to Todo."
  else
    mend_claim "$issue" "$head" || continue
  fi
done

# A claim whose branch is gone: an issue labelled agent:claimed with neither agent/<issue> nor agent/<issue>-<slug> on the
# remote, nor an open pull request from such a branch. The branch is the lock, so the label holds nothing, yet next.sh
# skips the issue for good, and the loop above, which starts from the branches, never sees it. GitHub deletes a branch
# once its pull request merges, and an issue that merge did not close ("Part of #130") stays open with the label.
# A pull request from a branch of another name holds no claim, as it holds none for the lease: the lock is the name. One
# from agent/<issue> in any repository, a fork's included, is the claim's work under review and keeps it.
# Unknown is not "none": a lookup that fails leaves the issue as it is until the next run.
if ! claimed="$(board_pages "repos/$repo/issues?state=open&labels=$(board_uri agent:claimed)")" ||
  ! open_pulls="$(board_pages "repos/$repo/pulls?state=open")"; then
  echo "Listing the claimed issues or the open pull requests failed (above); claims without a branch were not checked." >&2
  exit 1
fi
for issue in $(jq -r 'map(select(has("pull_request") | not)) | .[].number' <<< "$claimed"); do
  branch="$(board_branch_for "$issue")" || continue
  [ -z "$branch" ] || continue
  held="$(jq --arg issue "$issue" 'any(.[]; .head.ref | test("^agent/" + $issue + "(-.*)?$"))' <<< "$open_pulls")" || continue
  [ "$held" = false ] || continue

  issue_state="$(board_issue "$issue")" || continue
  escalated=false
  if jq -e 'any(.labels[]; .name == "agent:blocked" or (.name | startswith("needs:")))' <<< "$issue_state" > /dev/null; then
    escalated=true
  fi
  read_items || continue
  status="$(status_of "$issue")" || continue
  # The fields go first and the label last: a write that fails leaves the label on, so the next run finds the claim
  # again and finishes it. The label gone first, a failed write left an issue with neither label nor branch, which no
  # run looks at again. An escalation keeps its executor for the developer and shows Blocked, as a parked branch's does.
  if [ "$escalated" = false ]; then
    board_status "$issue" Todo || continue
    board_executor "$issue" "" || continue
  elif [ "$status" = Claimed ]; then
    board_status "$issue" Blocked || continue
  fi
  board_unclaim "$issue" || continue
  # A branch that appeared meanwhile is a claim, and next.sh may have written its label and fields before this run's
  # own writes: the label goes back on, with Claimed and the executor its claim commit names. One that cannot be looked
  # up may be a claim: the label goes back on, and the next run decides.
  if ! branch="$(board_branch_for "$issue")"; then
    board_add_label "$issue" agent:claimed
    continue
  fi
  if [ -n "$branch" ]; then
    board_add_label "$issue" agent:claimed
    if head="$(board_fetch "$branch")" && ! board_parked "$head"; then
      board_status "$issue" Claimed
      board_executor "$issue" "$(board_executor_of "$head")"
    fi
    continue
  fi
  if [ "$escalated" = false ]; then
    board_comment "$issue" "\`agent:claimed\` held nothing: \`agent/$issue\` is gone (GitHub deletes a branch once its pull request merges) and no open pull request comes from it. The branch is the lock, so the claim has ended. Back to Todo."
  else
    board_comment "$issue" "\`agent:claimed\` held nothing: \`agent/$issue\` is gone (GitHub deletes a branch once its pull request merges) and no open pull request comes from it. The branch is the lock, so the claim has ended; the issue stays escalated."
  fi
  echo "Freed #$issue: its branch is gone."
done

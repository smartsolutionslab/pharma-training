#!/usr/bin/env bash
# Takes the board's labels off a closed issue (board protocol, docs/adr): agent:* and needs:* describe work that is
# waiting, claimed or escalated, and a closed issue is none of these. lane:* and context:* stay, for filtering.
# Usage: closed.sh <issue>
# An issue reopened before this runs keeps its labels: it is open again, and its state is what it was.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

issue="$1"

board_labels_jq='[.labels[].name | select(startswith("agent:") or startswith("needs:"))] | .[]'

state="$(board_issue "$issue")"
if [ "$(jq -r .state <<< "$state")" != closed ]; then
  echo "#$issue is open; its labels stay."
  exit 0
fi

labels="$(jq -r "$board_labels_jq" <<< "$state")"
if [ -z "$labels" ]; then
  echo "#$issue has no board labels; nothing to do."
  exit 0
fi

failed=false
while read -r label; do
  # A label someone else removed meanwhile is gone either way; one still on the issue is a failure.
  if ! board_remove_label "$issue" "$label"; then
    if ! after="$(board_issue "$issue")" || jq -e --arg label "$label" 'any(.labels[]; .name == $label)' <<< "$after" > /dev/null; then
      echo "Could not remove $label from #$issue." >&2
      failed=true
      continue
    fi
  fi
  echo "Removed $label from #$issue."
done <<< "$labels"

[ "$failed" = false ]

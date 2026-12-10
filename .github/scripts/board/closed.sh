#!/usr/bin/env bash
# Takes the board's labels off a closed issue (board protocol, docs/adr): agent:* and needs:* describe work that is
# waiting, claimed or escalated, and a closed issue is none of these. lane:* and context:* stay, for filtering.
# Usage: closed.sh <issue>
# An issue reopened before this runs keeps its labels: it is open again, and its state is what it was.
# The cleanup is board_clear_closed (lib.sh); the janitor runs it too, for a close whose run GitHub never started.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

board_clear_closed "$1"

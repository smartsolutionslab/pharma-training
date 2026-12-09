# 0061: The janitor derives the board from the branch

**Status:** Accepted (#632, #635); the closed-issue backstop added after #570 and #635 missed their `board-closed` runs. Amends the board protocol (`docs/adr/fabric/base-fabric.md`).

## Context

The janitor repaired claims by writing `agent:claimed`, `Status` and `Executor`, none of which has a compare-and-swap. On #630 each repair added for one race opened the next:

- a failed restore left a live claim in Todo;
- a repair put the label back on a claim being released;
- decisions used a board read taken at the start of the run, so a Status a person set meanwhile was overwritten;
- a failed cleanup write left a racing claim in Todo.

Each left a state that no later run looked at again. #632 fixed the label part; this decision covers the fields. The design is `docs/specs/632-janitor-derives-the-board-from-the-branch.md`.

## Decision

- **The branch `agent/<issue>` is the only truth.** It is active (its last commit is not a release), parked, or gone with no open pull request from `agent/<issue>`. That decides the label and the fields; nothing else does.
- **Every run derives, for every open issue that has such a branch, the label `agent:claimed`, the Status Claimed or Blocked on the board, or any Executor on the board, whatever the item's Status (two overlapping runs can leave a claim's executor behind, under Todo or under a Status a person set; only an executor a claim named is cleared):**
  - active: labelled, Claimed, and the executor of the newest claim commit;
  - parked or gone: no label, and Todo with no executor, or Blocked with its executor kept when escalated;
  - an active claim that is escalated (`escalate.sh` in flight) is left to the lease;
  - an issue with a person assigned is theirs, without exception (AGENTS.md): its branch, label and fields are not touched, not even by the lease. `escalate.sh` assigns last, so an escalation that stopped half-way is not assigned yet and is still finished as escalated;
  - a closed issue is left to `closed.sh`, which the janitor backs up below.
- **It writes only differences, decided from reads of that issue taken just before the write**, never from the read of the whole run, which only decides whether to look. After writing, it reads the branch again and derives again if it moved (at most three rounds). A read or write that fails leaves the issue to the next run, which derives it from scratch.
- **An ended claim's Status is written last.** A branchless issue without the label is a candidate only while it shows Claimed or Blocked, so its executor is cleared first: a run that stops after one write leaves it a candidate, and the next run finishes the cleanup.
- **It writes only what the scripts own:** a Status of none, Todo, Claimed or Blocked, and an Executor that is empty or was named by a claim of the issue (its claim commits, or without a branch the claim comments of someone who can push, where an author GitHub has no permission record of, such as an app's bot, cannot; #660, #668). In Progress, In Review, Done and any Executor someone else set are never written. Blocked belongs to the scripts (owner, 2026-12-06): one without an escalation label goes back to Todo or Claimed.
- **A read that may be incomplete is a failed read** (#660). `gh project item-list` returns at most its `--limit` items and drops the rest without a word. A read that fills the limit, or holds fewer items than the board's `totalCount`, is a failed read, never "no status", which the scripts would take as theirs to overwrite.
- **A board it cannot read stops the field writes alone** (#656). Without `BOARD_TOKEN` (the workflow falls back to `github.token`, which cannot read a Projects board), or in an outage, the janitor still derives the label from the branch, posts the lapse and freed comments, and parks lapsed branches. It writes no field and ends the run failed so the error shows. The label holds `next.sh` back; the fields only show the state. An item left showing Claimed or an executor stays a candidate, and the first run that can read the board brings it in line.
- **A closed issue stays `closed.sh`'s, and the janitor backs it up** (#570, #635). GitHub does not start every `issues: closed` run, and an issue whose run never started kept `agent:ready` and `agent:claimed` until someone ran `closed.sh` by hand. The janitor's last pass searches for closed issues holding a state label (`board_state_labels` in `lib.sh`, the labels `setup.sh` creates; one query per label, since the issues API filters labels with AND) and runs `closed.sh`'s cleanup on each: `board_clear_closed` in `lib.sh`, the one implementation, which reads the issue again, leaves a reopened one alone and takes off every `agent:*` and `needs:*` label without a comment. A failed search or removal is logged and left to the next run; it does not stop the other passes.
- **The lease is the one transition:** the janitor parks the head whose age it checked, then derives as for any parked branch.
- **The board is named in the repository variables `BOARD_PROJECT_OWNER` and `BOARD_PROJECT_NUMBER`, which the workflows pass, and never in `.github/board.env`.** Board fields are a GitHub Project, which only GraphQL reaches (`gh project`), and Claude Code's cloud sessions refuse GraphQL. With the project in `board.env`, every `next.sh`, `release.sh` and `escalate.sh` in such a session would fail on its field write. With it in the variables alone, agents work on labels and comments, and the janitor brings the fields in line within the hour.

## Consequences

- Whatever a crash, a failed call or a racing writer leaves, the next run that finds the branch standing still derives the same values: the board converges within an hour.
- A person's write in the moment between the janitor's read and its write of the same field can still be lost: neither the labels API nor Projects offer a compare-and-swap. The owner accepted that window (2026-12-06).
- A person who sets a script-owned value by hand sees it reverted: release, escalate or add a `needs:*` label instead.
- Each run reads the board once and each issue to repair once more; each field write is one call, since the board's id and fields are read once per run.
- Without a board, the run is labels and comments only, as before.
- A closed issue whose `board-closed` run never started loses its board labels within the hour. Each run spends one search per state label (more only past 100 matches), within the search API's 30 requests a minute.

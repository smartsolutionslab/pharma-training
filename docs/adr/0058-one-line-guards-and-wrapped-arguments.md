# 0058: One-line guards, and the arguments of a long call one per line

**Status:** Accepted. Changes one sentence of AGENTS.md ("Project structure (base)", code style: braces) and adds
another, and relaxes `csharp_prefer_braces` in `.editorconfig` from `true` to `when_multiline`. That overrides
"braces on every block (IDE0011)" in `docs/adr/fabric/base-core.md` for this project, ahead of the generator, as ADR
0057 does for its two rules; `fabric upgrade` conflicts on `.editorconfig` and AGENTS.md until the generator adopts
the same.

## Context

- A second manual refactoring, of Compliance's `AssignCourseHandler` and Assessment's handlers and consumers, went
  past ADR 0057's two rules. It showed two more habits:
  - A guard, an `if` whose only statement leaves (`return Failure(...)`, `return`, `continue`), was written on one
    line without braces: `if (learners.Count == 0) return Failure(AssignmentFailures.NoLearners());`. Guards whose
    single line would have been longer than 120 characters kept their braces, and so did every `if` with more than
    one statement.
  - A call whose line ran past 120 characters (`ComplianceAccess.RequireAsync(...)` at 136, `Assignment.Assign(...)`
    at 165) was broken one argument per line, the way ADR 0057 breaks parameters. Calls that fit, two-argument ones
    included, stayed on their line.
- The project asked for the opposite of the first habit (braces on every `if`, IDE0011 at `true`) and for nothing
  about the second. Again the refactoring was partial: a 129-character `ActiveLearnersAsync(...)` stayed on one line.

## Decision

- **A guard stands on one line without braces when it fits in 120 characters.** A guard is an `if` without an `else`
  (and not itself an `else if`) whose block holds a single `return`, `throw`, `continue` or `break` and no comment.
  One that does not fit keeps its braces; so does every other `if`. The architecture rule
  `GuardClausesStandOnOneLine` fails a braced guard that would fit. `csharp_prefer_braces = when_multiline` keeps
  IDE0011 failing a brace-less statement that spans lines, so a guard never wraps without braces.
- **Every other body keeps its braces, however short.** `when_multiline` alone would let IDE0011 accept any body that
  fits on one line (`if (ready) Save();`, `foreach (var item in items) Process(item);`), which the braces rule never
  allowed. The architecture rule `OnlyGuardsGoWithoutBraces` fails the body of an `if`, `else`, `for`, `foreach`,
  `while`, `do`, `using`, `lock` or `fixed` that is not a block, unless it is a guard as defined above. An `else if`
  and stacked `using` statements over one block stay as written, as IDE0011 leaves them. (Added after the PR's review.)
- **A guard written without braces must fit too.** `GuardClausesStandOnOneLine` only sees braced guards, so a guard
  already without braces on a line longer than 120 characters, or wrapped onto two, passed every check.
  `OnlyGuardsGoWithoutBraces` fails it, and it keeps its braces like any guard that does not fit. Moving code a level
  deeper is how one appears: the wrapped endpoint lambdas left one 122-character guard in `QuestionEndpoints`, which
  got its braces back. (Added after the PR's third review.)
- **A call whose two or more arguments sit on a line longer than 120 characters puts each on a line of its own**:
  invocations, `new` and target-typed `new()`, constructor initializers. The longest argument list on the line is
  wrapped first (in `Ensure.That(a, b).Satisfies(predicate, "message")` that is `Satisfies`'s), then each new line is
  checked again. What counts is a line on which two or more of the list's arguments start, wherever the parentheses
  are: a call broken only after `(`, or one whose `)` alone moved to the next line, is checked like one on a single
  line (added after the PR's review; it wrapped 63 more calls, most of them a route and its handler on `MapPost(...)`'s
  line). Attributes (`[InlineData(...)]`) and calls inside an interpolated string are left alone. The architecture rule
  `ArgumentsOfALongCallAreOnePerLine` checks it.
- Unlike ADR 0057's parameters, both rules are measured against a line length: a two-argument call or a guard is short
  far more often than not, and wrapping every one would bury the code it is part of. The 120 characters are what the
  refactoring kept to; both rules name the number once, as `MaximumLineLength`.
- Both rules parse `src/` and `tests/` with Roslyn and exempt EF Core migrations. The whole code base was converted at
  once, mechanically (788 guards, about 6000 argument lists, most of them in tests), so the rules hold from the commit
  that introduces them.

## Consequences

- Guard clauses at the top of a handler read as one list of refusals instead of a column of braces.
- A diff that adds an argument to a long call touches one line. A line can still pass 120 characters where it passes
  a single long argument (a message, a lambda); neither rule asks for anything there.
- The 120 characters are a line's length, indentation included: moving code a level deeper can make a guard need its
  braces again or a call need wrapping, and the architecture tests say so.

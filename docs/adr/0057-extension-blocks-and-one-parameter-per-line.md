# 0057: Extension blocks, and one parameter per line

**Status:** Superseded by the generator's own decision, [base-core](fabric/base-core.md) ("Four style rules the analyzers
cannot express are architecture rules"), with fabric 0.12.0 (#676). The generated sentences in AGENTS.md and the
generated rules `ExtensionMembersAreDeclaredInExtensionBlocks` and `DeclaredParametersAreOnePerLine` replaced the
project's; where the text below differs from that ADR, that ADR holds. What follows is the history of the decision.

## Context

- A manual refactoring of Assessment's Application project (its commands, queries, DTOs, handlers and
  `ExaminationMappings`) showed two habits nothing in the project asked for or checked:
  - `ExaminationMappings` declared its mappings in C# 14 `extension(Examination examination) { ... }` blocks instead
    of static methods whose first parameter carries `this`. The project had 252 of the latter in 186 files.
  - Parameter lists were broken one parameter per line, a positional record of two short parameters
    (`AssessmentAnswerOptionDto(Guid Id, string Text)`) as much as a 160-character primary constructor.
- The refactoring was partial: in the same files, a 143-character `StoreAsync(...)` and a 109-character primary
  constructor stayed on one line. A rule that only some files follow is a review comment waiting to happen, and
  neither `dotnet format` nor any analyzer in the build enforces either habit.

## Decision

- **Extension members are declared in extension blocks.** A static method with a `this` parameter does not pass the
  architecture rule `ExtensionMembersAreDeclaredInExtensionBlocks`. Consecutive members with the same receiver share
  a block; a type parameter the receiver uses moves to the block. The compiler emits the same static methods, so no
  caller changes, and EF Core still translates the mappings' expressions.
- **A declaration with two or more parameters puts each on a line of its own**, whatever the line's length: methods,
  constructors, operators, local functions, delegates, indexers, primary constructors and positional records. One
  parameter stays on the declaration's line. A lambda's parameters are not a declaration's: the minimal API endpoints'
  lambdas stay as written. The architecture rule `DeclaredParametersAreOnePerLine` checks it.
- Both rules parse `src/` and `tests/` with Roslyn (not grep) and exempt EF Core migrations, which `dotnet ef`
  generates (AGENTS.md).
- The whole code base was converted at once, mechanically, so the rules hold from the commit that introduces them.

## Consequences

- Signatures grow by a line per parameter; a long list of parameters becomes visible as one, and a diff that adds a
  parameter touches one line.
- Files the generator wrote (`Wiring/`, the AppHost, ServiceDefaults, the architecture rules) now differ from its
  templates; `fabric upgrade` conflicts on them until the generator adopts the same rules.
- A length-based rule (wrap past 120 characters) was rejected: it needs judgement at the boundary and an
  `.editorconfig` setting that `dotnet format` does not enforce.

# Plan: improve the project through Software Fabric, and keep it upgradable

**Status:** Accepted by the owner on 2026-12-09, every open decision as recommended (section 9). The generator
decisions in section 5 become ADRs in `smartsolutionslab/software-fabric`; the project-only items in section 7 become
issues here (section 8).

**Where it comes from:** a read-only review of the whole repository on 2026-12-09, by seven reviewers (Editorial;
Organisation and Compliance; Learning, Assessment and Certification; Catalog, Assistant and cross-module duplication;
infrastructure; tests; frontend). Every finding was checked against the code; the ones the plan builds on were
re-checked by hand. It also builds on four owner decisions of the same day:

1. **Every refactoring is also an improvement of the fabric.** The project stays upgradable with `fabric upgrade` and
   extensible with `fabric add-module`; nothing is fixed here in a way the generator would undo or conflict with.
2. **`Result<TValue, TError>` must get simpler with .NET 11 and C# 15**, and **`Option<T>` mostly hides a nullable**: in
   most places it should go.
3. **Logging must be more thorough.**
4. **Service registration reads as a module:** a type named `…Module` whose registrations are one fluent chain (the
   shape of Smart Sentinel Eye's `OverlayDesignerApiModule`). **Endpoints keep calling `IDispatcher`.**

## 1. How the fabric treats this project (verified)

| Fact | Source |
| --- | --- |
| The project was written by fabric **0.10.0** (`f99b0dba`) and has **never been upgraded**. The generator's `main` is at **0.12.0** (`292b57e`). | `fabric.yaml`, software-fabric `Directory.Build.props` |
| `fabric upgrade` regenerates the old and the new version for the same `fabric.yaml` and **merges every file three ways**. A file only the generator changed takes the new version; a file only the project changed keeps its edits; a file both changed is merged, overlapping edits are git conflicts. **A file the project added is in neither tree and is never touched.** | fabric ADR-0016 E4 |
| `fabric add-module` refuses a project recorded with another generator version: upgrade first. | ADR-0016 D5 (a) |
| `fabric change --set <dimension>=<option>` exists only for dimensions marked `changeable`: today presentation-only ones (colour scheme, font) and, by the amendment of #861, dimensions a pilot built by hand before the pack existed (email, blob storage, deploy target). **`backend.result-style` and `backend.absence` are not changeable.** | ADR-0016 C1–C3, ADR-0019 |
| Before 1.0.0 every minor release may break (D7). | ADR-0016 D7 |
| `AGENTS.md` is assembled from every pack's `agents-md`; `docs/adr/fabric/*` are the packs' ADRs. A rule written only into this project's `AGENTS.md` conflicts at the next upgrade. | slots.md, ADR-0018 |
| `base/core` owns `src/Modules/<M>/<M>.Api/<M>Module.cs` and every module csproj; the style, CQRS and other packs own the module code they write. | `docs/slots.md` |
| Share of generated files: `src/**/*.cs` 200 of 1,761; `web/app/src` 160 of 582; architecture rules 73 of 118. | `git ls-tree f99b0dba` |
| The project's own rules **ADR 0057 and 0058** (extension blocks, one parameter per line, one-line guards, wrapped arguments) are **not in the generator yet**; every generated file they reshaped conflicts at each upgrade until they are. | grep over software-fabric `packs/` |
| The upgrade to 0.12 is tracked upstream as software-fabric#878 (`needs:human`). It expects conflicts in the AppHost, `AspireFixture` and `ci.yml`. | software-fabric#878 |
| software-fabric is **public**, and its agents cannot read this repository. | software-fabric#878 |

## 2. Rules for every change in this plan

- **U1. Upgrade before touching generated files.** Run the upgrade to the newest release first (phase 0), so that a fix
  is made against the tree the next upgrade merges with.
- **U2. A defect in a generated file is fixed in the template.** The fix goes into the template in software-fabric
  first, and reaches this project through `fabric upgrade`.
- **U3. An urgent fix may come ahead of the generator, byte-identical.** Only a security fix or a bug may be made here
  before the release that carries it. The project's change must be byte-identical to the template change, so the merge
  sees one change and no conflict. A project ADR "ahead of the generator" records it, as 0057 and 0058 do, and names
  the upstream issue.
- **U4. Generated per-module files are never consolidated or deleted here.** That would be a modify/delete conflict per
  module (see ADR 0055). A consolidation goes into the template as a generic base plus a one-line file per module, so
  `fabric add-module` writes the new shape too.
- **U5. The project's own code goes into files the project owns.** A generated file is touched only where it offers a
  hook (section 5, D4), and never with lines next to template lines that the template may change.
- **U6. A generic building block the project needs is built here as a new file and proposed as a pack feature.**
  Generic means not tied to the domain (a claim reader, an advisory lock, a paging helper). It is built under the path
  and name the pack would give it. When a release brings the pack's version, the project deletes its own copy in the
  upgrade's PR. An add/add of differing files conflicts; an identical pair does not.
- **U7. A changed choice is never a hand edit.** A different option for `result-style` or `absence` reaches the project
  only through a catalog option and `fabric change`. Editing `fabric.yaml` or the Kernel by hand would make every later
  base wrong.
- **U8. Upstream issues are public and stand alone.** They describe the template, the generated shape and a minimal
  reproduction, never this project's code, domain or data. The agents there cannot read this repository.
- **U9. Project issues wait on upstream ones through the board.** A project issue that needs an upstream release names
  it under `## Depends on` as `smartsolutionslab/software-fabric#N`; `next.sh` holds it until that issue is closed.
- **U10. Every upstream change ships with an upgrade test on an edited project.** A pack change that touches a file
  projects are expected to edit carries such a test (profile CI's upgrade job, ADR-0016 D6). The test edits the file
  through its hook and upgrades from the previous release with no conflict.
- **U11. Every PR passes every check, and no rule is switched off.**
  - A rule a release adds is met in the PR that takes the release, when one PR can meet it.
  - A rule that existing projects cannot meet at once ships report-only for one minor release, the way D3's transition
    API does, and fails from the next minor on. That covers the `…Identifier` names, primitives in every model, `!` in
    `src/`, and a probe per rule. Report-only means it lists what does not comply without failing.
  - The project's per-module issues close before the project takes the minor that enforces the rule.
  - A change of a module's own choices lands together with that module's migration (D15).

## 3. Phase 0: preconditions

| # | Step | Where | Notes |
| --- | --- | --- | --- |
| 0.1 | Bring ADR 0057 and 0058's style rules into the generator: extension blocks, one declared parameter per line, wrapped long calls, one-line guards. That covers the rules `ExtensionMembersAreDeclaredInExtensionBlocks`, `DeclaredParametersAreOnePerLine`, `ArgumentsOfALongCallAreOnePerLine`, `GuardClausesStandOnOneLine` and `OnlyGuardsGoWithoutBraces`, the `.editorconfig` and the `AGENTS.md` code-style lines, applied to every template. | software-fabric, lane `generator` | Without it every generated file this project reformatted conflicts at each upgrade, and every later step multiplies the conflicts. |
| 0.2 | Upgrade the project to the newest release (0.12 or the one carrying 0.1), resolving the conflicts #878 expects. Afterwards, check #878's list: `--no-build` starts, CI timeouts, fixture start-up time. | here, lane `infra` | Waits for the release that carries 0.1 (owner, 2026-12-09), so the project upgrades once. |
| 0.3 | Record the conflict list of 0.2 in software-fabric#878, verbatim. | upstream comment | It tells the generator which templates projects edit most, which is input for D4. |

## 4. Phase 1: urgent fixes in templates (ahead of the generator allowed, U3)

| # | Defect | Template | Lane |
| --- | --- | --- | --- |
| 1.1 | Five workflows declare no `permissions:`. While the repository's default token can write, code from a pull request (and any package it installs) runs with a token that can push, label and approve pull requests. | `base/core` `ci.yml`, `test/discipline/red-first` `red-first.yml`, `base/fabric` `agent-executor.yml` and `commit-messages.yml`, `backend/llm/extras/evals` `evals.yml` | ci |
| 1.2 | The hand-rolled `Dispatcher` calls `HandleAsync` through `MethodInfo.Invoke` without `BindingFlags.DoNotWrapExceptions`. A handler that throws synchronously surfaces as `TargetInvocationException`, so a `GuardException` answers 500 instead of 400 and a unique violation 500 instead of 409. It also reflects on every call. | `backend/mediator/hand-rolled/templates/Dispatcher.cs.sbn:26` | packs-backend |
| 1.3 | `new QueryClient()` has no defaults, so every 4xx is retried three times with backoff: a 404 shows a skeleton for about 7 s. | `frontend/state/*/templates/query-provider.ts(x).sbn` (four packs) | packs-frontend |
| 1.4 | Generated tests assert through `?.` (`me?.Name.ShouldBe(...)`), which asserts nothing when the value is null. `paths?.AsObject() ?? []` passes on an empty document. | `HostTests`, `ListEndpointsArePagedTests` templates | packs-backend |

Project items that belong with them but live in project-owned code (section 7): the agent-run size limit fails open,
Retry-After is lost on 204 results, and the same `?.` assertions appear in the project's own tests.

## 5. Phase 2: generator decisions (generator ADRs, then packs)

Each D is one ADR (or one section of a combined ADR) in software-fabric, decided by the owner, then built as issues
there. Each states how existing projects move onto it without conflicts.

### D1. `backend.result-style: union`: a result that is a C# 15 union

**Today (measured in this project):**
- 597 signatures name `Result<,>`; the error type is `ApiError` in 413 of them.
- The result is consumed as a union in only 13 switches.
- It is unwrapped by hand 168 times (`IsFailure`/`IsSuccess`) and its `.Error` read 185 times.
- `Result<X, Y>.Success/Failure` is still spelled out 81 times, against the rule.
- The Kernel needs `SuccessOutcome`, `FailureOutcome`, `Outcome`, the `IUnionMembers` plumbing, a `#pragma` and a
  workaround for the coverage `InvalidProgramException` (software-fabric#817).

**Proposal:** a new option of `backend.result-style`, beside `typed-outcomes` and `minimal`:

```csharp
public union Result<T>(T, ApiError) where T : notnull;            // Application and Api
public union Result<T, TError>(T, TError) where T : notnull where TError : notnull;   // Domain, with DomainError or an error union

if (await invoices.FindAsync(id, cancellationToken) is not { } invoice) return InvoiceFailures.NotFound(id);
return invoice.ToDto();                                             // no Success(...), no Failure(...)

if (paid is ApiError error) return error;                           // passes the error on into a result of another type
result switch { InvoiceDto dto => ..., ApiError error => ... }      // a missing case is CS8509, the build fails
```

**Verified with SDK 11.0.100, `LangVersion latest`, `TreatWarningsAsErrors`:**
- a generic union declaration;
- implicit conversion from either case;
- `is ApiError` passing a failure on into a result of another type;
- an exhaustive switch without a discard (CS8509 on a missing case);
- a generic consumer (`extension<T>(Result<T> result)` switching on `ApiError` and `T`), the shape `ToHttpResult`
  needs;
- a union with a body for helper members.

**Decided by the owner on 2026-12-09:** yes, the result becomes a union. The measure is how it reads where it is used.
This endpoint line is what it must no longer take:

```csharp
// today
return Result<Unit, ApiError>.Failure(ExaminationFailures.IdentityIncomplete()).ToNoContentHttpResult();

// with D1: an ApiError becomes the problem answer itself (ProblemHttpResult converts into any Results<..., ProblemHttpResult>)
return ExaminationFailures.IdentityIncomplete().ToProblem();

// with D11 and D10's caller binding the line disappears: the endpoint takes ExaminationId and Learner as parameters
```

`ApiError.ToProblem()` returning `ProblemHttpResult` was verified in a minimal API on SDK 11.0.100: it converts
implicitly into `Results<Ok<T>, ProblemHttpResult>`, and the answer carries the status and the error's `code`. The
`errors/result` pack provides it beside `ToHttpResult`, so no endpoint names `Result<,>`'s type arguments again.

**Open in the ADR:**
- A value-type `T` is boxed (`Result<int>`).
- Whether compiler-generated unions avoid #817's `InvalidProgramException` under coverage must be proven in the nightly
  matrix before the option is `supported`.
- What `Unit` becomes for commands that return nothing.

**Packs that read the choice (ADR-0006 branches):**
- `backend/errors/result`: `ToHttpResult`, `ErrorResponses`
- `backend/llm/agents/agent-framework`: `DispatcherTool`, which unwraps results
- the mediator packs
- the module-style packs (Domain results)
- the architecture rules on results
- each pack's `agents-md` section

### D2. `backend.absence`: make `nullable` the way out of `Option<T>`

**Decided by the owner on 2026-12-09:** absence is modelled by what it means.

| What "absent" means | How it is written | Example |
| --- | --- | --- |
| Something is technically missing: a lookup found nothing, an input is optional, a column is nullable | `T?`, read with `is not { } x` | `Task<CourseVersion?> FindAsync(...)` |
| Being absent is a state of the domain | a type per state, or a union of them, instead of an optional field | a membership that is invited, active or ended instead of `Email?`, `InvitationExpiresAt?` and `!`; an examination that is open or exhausted instead of `Timestamp? ExhaustedAt` |
| "Not given" differs from "given as null" (agent tool arguments, PATCH) | a small type of its own, only there | an agent tool request's arguments |

- **The null-forgiving operator `!` is banned in `src/`** by an architecture rule or analyzer. It stays allowed in tests.
- **No sentinel value stands for absence:** no `Guid.Empty` as "no caller", no empty string as "no name".
- **The Domain may use `T?` for an attribute that is truly optional** (a description, a thumbnail). A lifecycle is never
  modelled as nullable fields: it takes state types.

The analysis that led to it follows.

**Today:**
- 339 uses of `Option<T>`.
- `.HasValue` is read 187 times, 134 of them as `if (!x.HasValue) return ...` followed by `.Value`.
- Only 13 switches, 10 `Match` and 1 `Map`.
- `Option.Value` is checked at run time only. `T?` with `<Nullable>enable</Nullable>` and `TreatWarningsAsErrors`
  (both on here) is checked by the compiler.

The catalog already has `backend.absence: nullable`.

**Proposal:**
- `nullable` becomes the recommended option.
- `if (await store.FindAsync(id, ct) is not { } x) return ...;` is the documented shape.
- The rule `NoNullableReturns` turns into its opposite for the option: no `Option<T>` remains.
- Where absence is a state of the domain, the module models the states as their own types or a union instead of an
  optional field: an invitation that is pending or accepted, an examination that is open or exhausted.

**Open:** agent tools use `Option<T>` to say "required, may be null" (`DispatcherTool`, `EveryAgentToolRequestIsValid`).
Under `nullable` a nullable parameter without a default says the same; the agent-framework pack branches on
`backend.absence`.

### D3. Moving an existing project onto D1 and D2

**The constraint:** ADR-0016 C2 allows `fabric change` only for presentation dimensions and for dimensions a pilot
built by hand. Result style and absence are neither: about 1,000 call sites in project code depend on them, and a
three-way merge does not rewrite project code.

**Proposal:** an amendment of ADR-0016 C2, alongside #861's, that marks both dimensions `changeable` under two
conditions:
- **(a) A transition release.** The new Kernel types keep the old API, so the project builds right after
  `fabric change`:
  - `Success()`, `Failure()`, `IsFailure`, `.Value` and `.Error` on the union;
  - `Option<T>` as a thin adapter over `T?`.
  An architecture rule counts the remaining old uses and reports them in the `fabric change` summary; it reports
  without failing until the transition API is removed (U11). The project migrates module by module, one issue per
  module.
- **(b) A codemod.** A Roslyn rewriter, shipped with the tool or as a test-only analyzer with a code fix, rewrites the
  mechanical cases: `return Success(x)` to `return x`, `if (r.IsFailure) return Failure(r.Error)` to
  `if (r is ApiError e) return e`, and `if (!o.HasValue) return ...; o.Value` to `is not { } v`.

**Decided by the owner on 2026-12-09:** as proposed. D15's module-scoped `fabric change` is part of the same amendment.

The transition API is removed in the next minor release after the change (D7: before 1.0 a minor may break). The order
in the project: phase 0, then the release carrying D1/D2/D3, then `fabric change --set backend.result-style=union
--set backend.absence=nullable` in its own PR, then the migration issues per module.

### D4. Modules register through a fluent, named module type, with a hook the project owns

**Wanted shape:** a type named `…Module` per layer, its registrations one fluent chain. Endpoints keep calling
`IDispatcher`, and handler and store discovery stays by convention, so adding a use case edits no list.

**Upgrade-safe design (verified to compile):**
- The generator writes, per module and layer, a `static partial class <Module><Layer>Module`:
  - Its extension block holds `Add<Module><Layer>(...)`, which chains the conventions (DbContext, stores, handlers,
    settings) and then calls a `static partial void AddOwnServices(...)` hook.
  - `<Module>Module : IModule` chains the layers:
    `services.AddCatalogApplication().AddCatalogInfrastructure(configuration).AddCatalogApi()`.
- The project's registrations go into its own file, `<Module><Layer>Module.Services.cs`. It implements the hook as one
  fluent chain and is never in base or theirs, so no upgrade touches it.
- A module without its own services has no such file: the compiler drops an unimplemented partial void method.
- The generated files stay untouched by the project, so a template change to the conventions merges cleanly.

**Decided by the owner on 2026-12-09:** as proposed.

**Today:** six modules put registrations directly into the generated `<Module>Module.cs`, in two shapes: one chained,
one statement by statement. Moving them into the hook file is part of the upgrade that brings D4.

**Open:**
- Does StyleCop SA1649 accept the partial's file name `<Type>.Services.cs`? If not, a different hook file name.
- The ADR 0057 extension-block rule applied to `partial` classes.
- `EveryModuleServiceIsRegisteredOnce` keeps guarding duplicates.

### D5. Logging that covers every use case

**Today:**
- The style is good: 88 source-generated `[LoggerMessage]`, OpenTelemetry logging with scopes, a request scope.
- The coverage is thin: 13 of 93 handlers and 19 of 46 consumers log; Catalog logs nothing.

**Decided by the owner on 2026-12-09:** as proposed.

**Proposal:**
- **In the mediator pack's `Dispatcher` (one place, every use case):** one structured entry per command and query:
  request type, duration, outcome, error code.
  - Commands log at Information.
  - Failures log at Information or Warning by status, 5xx and exceptions at Error.
  - Successful queries log at Debug.
  - An `Activity` per request.
- **Consumers:** the same entry through a Wolverine middleware or policy in the bus-library pack.
- **No personal data.** Messages carry ids, never names, e-mail addresses or IP addresses (this project's ADR 0029 and
  0036 already say so).
  - `Microsoft.Extensions.Compliance.Redaction` with data classification on DTO and event members that hold personal
    data.
  - An architecture rule that refuses `[LoggerMessage]` templates with placeholders such as `{Email}`, `{Name}`,
    `{Address}`, `{Ip}`, `{UserName}`.
- **`agents-md`:** what a module logs itself (business events at Information, with `[LoggerMessage]`), and what it
  must not.

### D6. Event-sourced modules save events and outbox in one transaction

Today the Marten append and the EF outbox commit are two transactions. To close the gap, Learning and Assessment carry
announcement markers, unannounced-event sweeps, reannounce commands and jobs: about half of their code that is not
domain. One event (`LearningSessionStartedV1`) is still not covered and can be lost; the project's ADR 0016 notes it.

**Decided by the owner on 2026-12-09:** the outbox, rather than more sweeps.

**Proposal:** the `module/event-store/marten` pack integrates Marten with Wolverine's outbox (`IntegrateWithWolverine`),
so events and outgoing envelopes commit together. The sweep machinery becomes unnecessary and is removed module by
module in the project.

**Done** with #676 (one transaction) and #732 (the sweeps). The markers and their tables go in two later releases.

### D7. Shared infrastructure fixes

- **One `NpgsqlDataSource` per host**, used by EF Core, Marten, Wolverine, RAG and the purge. Today there are up to five
  pools of 100 per replica against a small Flexible Server.
- **One classification of PostgreSQL errors** (23505, 40001, 40P01, 55P03, searched recursively through inner
  exceptions). Today four walkers disagree, so some lost races answer 500.
- **A `ProblemExceptionHandler` base** for the four exception handlers.
- **The edge** gets the exception handler and compiles only the part of `src/Host` it needs. Today it carries Wolverine
  and the AG-UI server.
- **Wolverine:** `TypeLoadMode.Static` with pre-generated code in production; runtime compilation only in development.
- **One Azure OpenAI client** for chat and embeddings, and one blob container client and credential per host.

### D8. Architecture-test infrastructure

- **Per-module rule clones** (`TypeParametersExcludeNull`, `HandlersBuildNoDtos`, `EventsTakeValueObjectsByConstructor`,
  `HoldsNoPrimitives`, `DomainIsPure`, …; 32 % of the rule code here) become a generic rule in the base plus a one-line
  per-module file (U4).
- **Shared helpers:**
  - `Repository.Root`: 28 private copies today.
  - `Sources.All`: parsed once, with one language version. Five rules parse every file again today, some without the
    preview syntax `union` needs.
  - Cached `MappedServiceHosts`: about 96 host builds per run where 16 suffice.
- **A meta-test: every rule has a negative test** (a probe it must fail on). 97 of 118 rules have none here, among them
  `NoSecretInSettings`, `EveryEndpointDeclaresItsAuthorization` and `OnlyModulePoliciesCheckRoles`.
- **Rules that find nothing to check fail.** A rule whose scope is empty (a renamed assembly, a missing folder) reports
  that instead of passing.
- **A rule against `?.` before a Shouldly assertion.**
- **`tests/Fakes` as a class library** instead of `<Compile Include>` into fifteen projects.

### D9. The `AskTheModel` sample

Every module gets `Queries/AskTheModel` and its test ("When was invoice 7 paid?"). Deleting it here is a modify/delete
conflict whenever the template changes (ADR 0055 found the same for the samples).

**Proposal:** `add-module` writes it only with an explicit flag, or the generator stops writing it once the module has a
query of its own. Either way it leaves a way to delete it that upgrades respect.

### D11. Value objects in commands and queries, bound at the edge

**Decided by the owner on 2026-12-09:** commands **and queries** take value objects, not primitives.

**Today:**
- Strict DDD forbids primitives in commands, but allows them in queries and DTOs.
- Most queries of the strict modules carry primitives: Assessment 5 of 5, Certification 6 of 6, Editorial 6 of 7,
  Learning 3 of 3, Organisation 3 of 6, Compliance 1 of 5.
- Every endpoint turns route values into value objects by hand, so the same guards repeat. Editorial alone has
  `if (id == Guid.Empty)` 16 times and `Result<…>.Failure(...)` 35 times.

**Proposal (`module/ddd-depth/strict` and the API packs):**
- **Queries take value objects.** The rule that refuses primitives (`<Module>HoldsNoPrimitives`, by then the generic
  rule of D8) covers query records as well as commands. DTOs stay primitive: they are the wire contract and the OpenAPI
  document.
- **A value object binds itself from a route or query value.** Each value object has
  `public static bool TryParse(string?, IFormatProvider?, out T)`, one line that delegates to a Kernel helper over its
  `TryFrom`. The endpoint then takes `ExaminationId id` directly.
  - A malformed value is a 400 without a line of code, and so is a value its factory refuses (an empty Guid).
  - Verified in a minimal API on SDK 11.0.100. A default implementation on the interface is not enough: minimal APIs
    look for a public static `TryParse` on the type itself, and say so at the first request.
  - The generator writes the line into its id and value object templates, and `agents-md` tells people to copy it.
- **The caller binds too, in the Api layer and after an authorization check.**
  - **The binding type lives in the Api project.** A Domain type cannot bind itself from the token: `BindAsync` takes
    `HttpContext`, and the Domain references no ASP.NET. The Api project gets a caller type of its own (`<Module>Caller`,
    over D10's `SubjectId`) with `BindAsync`, and the endpoint passes the caller's domain identifier into the request.
  - **Whether the token names a person is checked before binding**, as an authorization requirement on the module's
    group. The authorization middleware runs before the endpoint binds its parameters; endpoint filters run only after
    it, so a filter would come too late.
    - A token without a person answers 403 with `<module>.identity-incomplete`, through an authorization result handler
      that writes problem details.
    - A binding that still finds nothing is a bug and answers 400, as the prototype showed.
  - The ADR verifies the 403 and its code end to end, for a signed-in token without a person.
- **JSON:**
  - One `JsonConverterFactory` for every `IValueObject<T>`, in the Kernel (System.Text.Json is in the BCL, so the
    Kernel still has no dependency). It is used by the host's JSON options, the event store and `DispatcherTool`.
  - An agent tool's schema then shows the primitive, and a value the factory refuses is a tool error the model sees.
  - `[ActingPerson]` already accepts a value object over a Guid.
- **The rule belongs to `ddd-depth: strict`.** Catalog and Assistant follow it once they are `ddd` (D15).

**Decided by the owner on 2026-12-09:** an id that cannot exist (an empty Guid) is invalid input and answers 400, like a
malformed one, instead of today's deliberate 404. The integration tests that expect 404 for it change in the module's
migration issue.

**Open in the ADR:** the error code of a 400 from binding must be the project's `invalid-argument`, through the host's
problem-details setup.

### D12. Identity types are named `…Identifier`

**Decided by the owner on 2026-12-09:** a strongly typed identity is named after what it identifies, followed by
`Identifier`: `QuestionIdentifier`, not `QuestionId`.

**Today:** 44 identity types under 18 names (`PersonId` 6×, `CourseVersionId` 5×, `CourseId` 5×, `MembershipId` 4×, …).
Their names occur about 6,800 times in `src/` and `tests/`, counting properties of the same name.

**Scope: the type is renamed, nothing that travels or is stored.**

| Renamed | Stays as it is |
| --- | --- |
| The id types in Domain, the commands and queries that take them, `IAggregateId` → `IAggregateIdentifier` | DTO members (`Guid Id`), routes (`{id}`), the OpenAPI document; members of integration events (a published event is never edited); column names (EF maps property names, not type names, so no migration); stored events (a value object is serialized as its value) |

**Decided by the owner on 2026-12-09:** only the types are renamed. Property and parameter names stay as they are
(`QuestionIdentifier QuestionId`).

**Where it lives:**
- **The generator:**
  - the id templates of the module style and DDD-depth packs (`SampleId.cs` → `SampleIdentifier.cs`);
  - the event-sourcing packs' `IAggregateId`;
  - the `agents-md` sections (`InvoiceId` → `InvoiceIdentifier`);
  - rules that match on names. `ToolRequestsTakeTheActorFromTheCaller` treats a type named `…PersonId` as a person,
    and its name rules strip a trailing `Id`/`Ids`. Both must accept `…Identifier`/`…Identifiers`.
- **This project:** a rename of the types, mechanical with the IDE's or Roslyn's rename, module by module. It runs after
  the upgrade that brings the rules, so the rules and the code agree.
- **An architecture rule:** an `IValueObject<Guid>` type whose name ends in `Id` fails.

### D13. Mappings in both directions are extension members in `*Mappings`

**Decided by the owner on 2026-12-09:** every conversion between a model and a DTO is an extension member in a
`*Mappings` class, both ways: model to DTO, and DTO (a request, an integration event, an answer from another service)
to model.

**Today:**
- **Model to DTO is nearly done.** 57 `*Mappings` classes, all of them extension blocks. Only Assistant's edge adapter
  builds DTOs outside them (`EdgeModules.cs:151,155`). The rule `<Module>HandlersBuildNoDtos` only looks at handlers.
- **DTO to model is written inline.**
  - Endpoints turn requests into value objects 26 times (`X.From(request.Y)`).
  - Consumers turn integration events into value objects 104 times (`X.From(message.Y)`).
  - Only a few enum mappings exist (`JobFunctionMappings.ToDomain()`).

**Proposal (CQRS packs and API-style pack):**
- **Model to DTO** stays as it is (`To<Name>Dto()`, `To<Name>DtoExpression()` for EF). The rule widens from handlers
  to every type outside `*Mappings`: no `new …Dto(` in endpoints, consumers or infrastructure adapters either.
- **Request to command or query:**
  - Each request has a `<Request>Mappings` in the module's Api project with `To<Command>(...)`. Values from the route
    and the caller are passed in: `request.ToAddQuestion(version)`.
  - With D11 a route value is already a value object, so the endpoint is one line:
    `dispatcher.SendAsync(request.ToAddQuestion(version), ct)`.
- **Integration event to model:** each consumed event has a `<Event>Mappings` in the consuming module's Application
  project with `To<Model>()`, e.g. `message.ToCourseVersionCopy()`. Its guards stay in the value object factories,
  where they are today.
- **Model to integration event** stays `To<Event>()`, as `…IntegrationEventMappings` already do.
- **An answer from another service** (Assistant's edge adapters) maps through internal records and `*Mappings` too.
- **Mappings stay pure**, as CQRS logical already says: no I/O, no `Result`, no logging. A conversion that can fail on
  input throws through the factory's guard (`GuardException`, 400 at the host). Anything a caller should expect is
  checked in the handler.
- **A rule:** `IValueObject.From`/`TryFrom` is not called in `Api/Endpoints` or `Consumers`; conversions happen in
  `*Mappings` or by binding (D11).
- **CRUD modules** (`cqrs: none`) follow the same shape for DTOs and requests.

**Decided by the owner on 2026-12-09:** the direction back is named after the type it produces, `To<Target>()`
(`request.ToAddQuestion(version)`, `message.ToCourseVersionCopy()`), as the direction out is `To<Name>Dto()`.

### D14. No primitives in any model, only at the wire

**Decided by the owner on 2026-12-09:** a model uses value objects and entity types, never `string`, `int`, `Guid` and
the like. This is to be avoided without exception.

**Measured on 2026-12-09:**
- **The strict modules' Domain projects are clean in their state.** No aggregate, entity, value object or event holds a
  primitive in a property or field; the rule `<Module>HoldsNoPrimitives` holds there. Their public methods take value
  objects too. Exceptions:
  - 12 `bool` predicates (`IsDraft`, `IsExpired(...)`);
  - the `PlainText` helpers the value objects validate their raw text with;
  - private helpers inside value objects (hashing, namespaces of derived ids).
- **The primitives are in models outside the Domain projects**, which the rule never looks at. Its roots are only the
  aggregates, the commands and the domain events.
  - **Copies of other modules' data and read models in Application (event-sourced modules):** Learning's
    `CourseVersionCopy`, `CourseVersionChapterCopy`, `MemberCopy`, `MembershipChangeCopy`, `MembershipEndingCopy`,
    `ErasedPersonCopy`, `ChapterPlacement`, `LearningSessionView`; Assessment's `TestDefinitionCopy`, `TestQuestionCopy`,
    `TestOptionCopy`, `HandledContentCompletion`.
  - **Application models:**
    - Certification's `CertificateContent`;
    - Editorial's `ChapterUpload`, `ThumbnailUpload`, `CourseContentPassage`, `FoundCourseContent` and the AI pipelines'
      `TestDraft*` and `ContentReview*`;
    - Organisation's `Account`, `AccountEmail` (`bool`) and `RequestedErasure`;
    - Learning's `LearningSessionStart`.
  - **Errors carrying raw ids:** `OptionNotInQuestion(Guid, Guid)`, `UnknownChapter`, `UnknownQuestion`.
  - **Result types in `Commands/`:** `RepublishedEvents`, `RequestedRetentionYears`.
  - **Queries:** covered by D11.
  - **Catalog's entities** (`CourseVersion`, `CourseChapter`, `CourseVersionRetirement`). Catalog is a CRUD module, whose
    style allows plain entities with primitives.

**Proposal (`module/ddd-depth/strict`, the generic rule of D8):**
- **Every type of the module is a root**, not only aggregates, commands and events. That covers Domain, Application and
  Infrastructure: read models, copies, application models, errors, queries (D11) and command results.
- **Primitives stay only at the wire and in technical plumbing:**
  - DTOs (`*Dto`), the Api's requests, integration events (`src/Contracts`);
  - answers parsed from another service (named `*Dto` or `*Answer` and mapped through D13);
  - settings bound from configuration;
  - the value objects' own raw value and their validation helpers;
  - infrastructure bookkeeping that is not a model (an outbox marker's stream version).
  - Each of these kinds is named in the rule, so nothing new hides behind a vague exception.
- **Public method signatures** of every model type take and return value objects. `bool` stays allowed for predicates,
  and framework contracts (`Equals`, `GetHashCode`, `CompareTo`) for what they are.
- **Read models and copies** keep their tables. EF Core maps value objects by convention in this project, so the columns
  stay as they are and no migration is needed for a rename of the CLR type alone. A column whose meaning changes is a
  migration like any other.
- **Wire to model and back go through D13's `*Mappings`.** The value object factories guard the values.

**Settled by D15:** Catalog and Assistant become `ddd` with `ddd-depth: strict`, so the rule covers them too. A CRUD
module of another project keeps its style's plain entities.

### D15. Catalog and Assistant move to `ddd`, through a module-scoped `fabric change`

**Decided by the owner on 2026-12-09:** Catalog and Assistant become DDD modules like the others: `module.style: ddd`,
`module.ddd-depth: strict`, `module.cqrs: logical`. Catalog is `crud` with `cqrs: none` today, Assistant `crud` with
`cqrs: logical`. `ddd-depth: strict` and `cqrs: logical` match the other modules and were confirmed by the owner on the
same day, as was the path through the generator rather than the fallback below.

**The constraint:** a module's choices are fixed. `fabric change` sets project choices only, and its catalog lint
refuses a module-scoped dimension (ADR-0016 C2: "`change` sets project choices; a module's choices are fixed"). Editing
`modules.catalog` in `fabric.yaml` by hand breaks U7. The next upgrade would build its base from the new choices for
files the project never had, and the CRUD pack's per-module files would stay behind as if the project had written them.

**Proposal (generator):** `fabric change --module <name> --set module.style=ddd --set module.ddd-depth=strict
--set module.cqrs=logical`, an amendment of ADR-0016 C2 beside D3's.
- **Same rules as C3.** The project must be at the running version, with a clean tree. Base is the generation with the
  module's old choices, theirs the one with its new choices, merged three ways. Overlaps are left as conflicts, and
  nothing is committed.
- **Per-module files of the old packs** that the project never edited are deleted. Ones it edited are left as
  modify/delete conflicts, the same as an upgrade.
- **The summary names what the project must migrate itself**, because a three-way merge does not rewrite project code:
  - entities become aggregates and value objects;
  - DTO mappings (D13);
  - the module's migrations;
  - the architecture rules the new style brings, which fail until the code complies.
- **The catalog's rules decide which transitions are allowed:** `crud → ddd`, and `ddd-depth light → strict`. Ones with
  their own data model, such as `→ event-sourced`, are refused.

**In this project, after phase 0 and the release that brings it.** Each module's change and its migration land in
**one** PR. The new style's rules fail until the module complies, so a PR with the change alone could not pass its
checks, and no rule is switched off in between (U11).
1. **Catalog, in one PR:** `fabric change --module catalog …`, then its migration:
   - Its copies of published courses (`CourseVersion`, `CourseChapter`, `CourseVersionRetirement`) become aggregates
     with identifiers (D12) and value objects (D14).
   - Queries take value objects (D11), and DTOs map through `*Mappings` (D13).
   - EF keeps the columns. A mapping that changes them gets an expand-and-contract migration (the Deployment section of
     AGENTS.md).
2. **Assistant, in one PR:** `fabric change --module assistant …`, then its migration:
   - `AssignCourse` and its learners' names, `PharmacyMember`, `RefusedPerson` and `CourseAssignmentOutcome` take value
     objects.
   - The answers parsed from the edge stay wire DTOs and map through D13.
   - Its empty DbContext stays.

**Fallback if the generator does not take it:** a migration by hand with a project ADR, in which the module's
per-module files are made byte-identical to what the running generator writes for the new choices. The way to get them
is to generate a scratch project with the same version and choices and copy the module's generated files. `fabric.yaml`
is edited in the same PR. This keeps the next base right, but only if the copy is exact. It is the weaker path, and U7
says why.

### D16. No service locator: dependencies come through the constructor

**Decided by the owner on 2026-12-09:** `IServiceProvider` is an anti-pattern; avoid it wherever possible. Taken as
proposed below.

**Measured on 2026-12-09 (`src/`, AppHost excluded): 92 uses** of `IServiceProvider`, `GetService`,
`GetRequiredService`, `CreateScope` or `IServiceScopeFactory`.
- **34 are composition**, in `Wiring/` (registration factories) and `MigrationRunner/Program.cs`. They stay.
- **Some are legitimate**, because they create a scope or resolve a type known only at run time:
  - the hand-rolled `Dispatcher` resolves a handler by request type (see software-fabric#916 for the typed delegate);
  - `DomainEventDispatch` creates a scope per reaction;
  - `PeriodicCommandService` creates a scope per run;
  - `IChatClient`/`IEmbeddingGenerator.GetService(Type, object?)` is a framework contract, not DI.
- **These are service location:**
  - every module's `<Module>DbContext(…, IServiceProvider services)`, together with `ModuleDbContext.Services`;
  - every module's `<Module>UnitOfWork(IServiceProvider services)`, which resolves its DbContext, Wolverine's outbox and
    its logger lazily (`ModuleUnitOfWork<TContext>`);
  - `IntegrationEventMetadata`, which resolves a `TimeProvider`;
  - `NoServices`, a null provider for tests;
  - `ToolAccess`, which resolves `EndpointDataSource` and the authorization services from the request's provider.

  All of them except `ToolAccess` are generated, per module or in the building blocks.

**Proposal (`base/core`, mediator, messaging and persistence packs):**
- **Every dependency comes through the constructor.**
  - A unit of work takes its `TContext`, `IDbContextOutbox<TContext>` and `ILogger<…>`.
  - A DbContext takes the interceptors it needs (`DomainEventDispatch`), not the provider.
  - `IntegrationEventMetadata` takes `TimeProvider`.
  - `NoServices` goes.
- **Where a scope is needed, `IServiceScopeFactory` alone.** Only in named infrastructure types: the dispatcher,
  domain-event dispatch, background services.
- **A rule:** `IServiceProvider`, `GetService`, `GetRequiredService` and `IServiceScopeFactory` appear only in
  `Wiring/`, `Program.cs` and those named types. They never appear in a module's Domain, Application, Infrastructure or
  Api code.
- **The ADR must find out why the resolution is lazy today**: a cycle between DbContext, interceptor and unit of work,
  or Wolverine's outbox being registered later. It breaks that cause instead of keeping the locator.
- **In the project:** `ToolAccess` becomes a service with constructor dependencies (project code). The rest arrives
  with the upgrade.

### D17. Primary constructors whose parameters initialize the members

**Decided by the owner on 2026-12-09:** use constructors with initializers. This means primary constructors whose
parameters initialize fields and properties directly, instead of a constructor body that assigns them (confirmed by the
owner).

**Measured on 2026-12-09:**
- 232 classes and structs already have a primary constructor; 105 of them write `private readonly T x = x;`.
- 47 classic constructors only assign their parameters to members (`MailNotSentException`, `MigrationGate`,
  `UserRateDecision`, …).
- AGENTS.md still tells people to assign with `this.gate = gate;` in a classic constructor.

**Proposal (`base/core` code style):**
- A constructor whose body only assigns parameters becomes a primary constructor. Its parameters initialize the
  members: `private readonly TimeProvider time = time;`, `public InvoiceNumber Number { get; } = number;`.
- A member that nothing reads more than once may use the parameter directly.
- Options and settings types use `required` and `init` properties, filled by object initializers.
- **A rule** fails on a constructor whose body consists only of member assignments from its parameters.
- AGENTS.md's `this.gate = gate;` line changes accordingly.

**Decided by the owner on 2026-12-09:** a constructor that guards its parameters (`Ensure.That(...)`) stays a classic
constructor. The rule leaves a constructor alone when its body holds anything besides member assignments from its
parameters, and `Ensure` does not change for this.

### D18. Deconstruction and patterns instead of reading members one by one

**Decided by the owner on 2026-12-09:** use deconstruction more. Taken as proposed below.

**Measured on 2026-12-09 (`src/`):**
- 7 `foreach` loops over dictionaries read `.Key` and `.Value`.
- 4 tuples are read as `.Item1`, `.Item2`.
- Positional records are everywhere, but switches and handlers mostly read their members one by one.

**Proposal:**
- `foreach (var (key, value) in …)`.
- A named tuple is deconstructed where it is received: `var (passed, total) = Score(...)`.
- Positional and property patterns in switches: `InvoicePaid(var id, var paidAt) => ...`,
  `is { Status: Published, Course: var course }`.
- The generated `.editorconfig` raises the IDE analyzers that exist for this to warnings, which the Release build
  fails on: IDE0042 (deconstruct a variable declaration), IDE0033 (use the tuple's names). Raising a rule is not
  silencing one.
- Templates and `agents-md` show the shapes.

### D19. C# 13 to 15 features where they fit

**Decided by the owner on 2026-12-09:** use the new features of C# 13 to 15 in general. Taken as proposed below.

**Verified on SDK 11.0.100, `LangVersion latest`, `TreatWarningsAsErrors`:**
- **C# 13:** `params` collections (`params ReadOnlySpan<T>`), `System.Threading.Lock`, partial properties.
- **C# 14:** the `field` keyword, null-conditional assignment (`a?.B = x`), `nameof(List<>)`, lambda parameter modifiers
  without types, partial constructors, user-defined compound assignment (`operator +=`), and extension static members
  beside the extension blocks already used.
- **C# 15:** unions (D1), and collection expression arguments (`[with(capacity: n), …]`, `[with(comparer), …]`).
- Dictionary expressions (`["a": 1]`) do **not** compile yet.

**Where they apply here (measured on 2026-12-09):**
- 2 `params T[]`.
- A `readonly object` used as a lock, among 14 `lock` statements.
- 8 `new List/HashSet/Dictionary<…>(capacity or comparer)` in `src/`, and 41 in tests.
- Properties that keep a backing field only to normalise or validate a value (`field`).
- Null checks that guard a single assignment.

**Proposal:**
- **Templates** use these features where they fit.
- **The generated `.editorconfig` raises the analyzers that exist** to warnings: IDE0330 (prefer `System.Threading.Lock`),
  the collection-expression rules IDE0300–IDE0305, and IDE0032 (auto property).
- **`agents-md` lists the features**, with one line each saying when to use them.
- **Each later language version gets the same review** when the SDK moves.

### D20. No long or nested object construction at the call site

**Decided by the owner on 2026-12-09:** avoid long, complicated object initializations where an object is used, and
directly as a parameter. Taken as proposed below, with the thresholds settled.

**Measured on 2026-12-09:**

| Shape | `src/` | `tests/` |
| --- | --- | --- |
| An object creation as an argument that spans five lines or more | 25 | 174 |
| An object initializer as an argument that spans four lines or more | 15 | 41 |
| An object creation as an argument that holds another object creation | 3 | 131 |

Examples: `DispatcherTool.cs:50`, `UnannouncedEvents.cs:66`, `AzureStoredBlobs.cs:40`, the error-response writers in
`Wiring/`, and the dispatch of a request built inline in endpoints, which D13 already moves into `request.To<Command>()`.

**Proposal:**
- An argument is a name or a short expression.
- **A complex object is built beforehand**, in one of these ways:
  - in a named local;
  - in a factory method named after what it makes;
  - in a `*Mappings` conversion (D13);
  - in tests, in a builder or object mother (`CourseVersionBuilder`, `EditorialPdfs`).
- **A rule** beside `ArgumentsOfALongCallAreOnePerLine` fails on an argument that is an object creation or initializer
  spanning more than three lines, or holding another object creation.
  - Allowed: collection expressions of simple values, lambdas (registrations), attributes.
  - It ships under U11's transition, because the tests hold most of the findings.

**Thresholds (owner, 2026-12-09):**
- An argument that is an object creation or initializer spans at most three lines and holds no other object creation.
- A target-typed `new()` with up to three simple arguments is always allowed.

### D10. Pack features from building blocks this project wrote by hand (U6)

| Building block | Copies here | Pack |
| --- | --- | --- |
| `extension(ClaimsPrincipal) { Option<Guid>/Guid? SubjectId() }` and an authorization requirement that the token names a person, checked before binding, with a 403 problem answer | 7, one already drifted | `backend/auth/*` |
| `HoldAdvisoryLockAsync(key, timeout)` with a parameterised `lock_timeout` | 5–6, one builds SQL by concatenation | `backend/database/postgres` |
| Limits and durations from configuration through options with `ValidateOnStart` | 4 plus a variant | `base/core` |
| A test helper for a loopback HTTP server that reports its exceptions and has no free-port race | 5 | test packs |
| Frontend: `QueryCache`/`MutationCache` `onError` hooks, `lib/paging.ts` (`usePageAddress`), a mutation `settle` helper, a `LoadFailure` component, `FormField` with the `textarea` and `native-select` components, `useFocusAfter`, and the pager of `DataTable` as `ListPager` | 3–8 each | state, ui-library, forms and data-grid packs |

## 6. Phase 3: taking the releases

**How the project waits for a release (owner, 2026-12-09).** A closed upstream issue reaches the project only through a
tag, since `fabric upgrade` takes a tagged version.
- Each planned release has an issue upstream that depends on the issues it carries. A maintainer closes it once the tag
  is pushed, because the tag publishes a package.
- Each release has an upgrade issue here that depends on the release issue.
- Project issues wait on the upgrade issue, never directly on an upstream issue.
- An upgrade issue also waits on the project issues that clear the previous release's report-only findings and
  transition API, since its release enforces them (U11, D3).

| Release | Carries | Upstream | Upgrade here | Then |
| --- | --- | --- | --- | --- |
| v0.12.0 | 0.1 style rules; phase 1 except 1.4 | software-fabric#940 | #676 | section 7 goes on |
| v0.13.0 | U11, 1.4, D1–D10, D15, D16 (transition API, report-only rules) | software-fabric#941 | #746 | #693, #710, #711–#719, #720, #728, #730, #732–#735 |
| v0.14.0 | D11–D14, D17–D20 report-only; removes the transition API, enforces v0.13.0 | software-fabric#942 | #747 (after #693, #711–#719, #734, #735) | #722–#727, #729, #731, #736–#745 |
| v0.15.0 | enforces v0.14.0's rules | software-fabric#943 | #748 (after the issues of the row above) | |

1.4 (assertions through `?.`) moves to v0.13.0 because its rule needs U11's report-only mode.

For every release that carries any of section 4 or 5:

1. `fabric upgrade` in its own PR (`build(fabric): upgrade to <version>`). Resolve the conflicts. Meet every rule the
   release adds in the same PR, or follow its transition (U11). Delete the project's own copies of building blocks the
   release now generates (U6). Move registrations into the D4 hook files when D4 arrives.
2. Follow the summary's "not guaranteed" list: lockfiles, migrations, `openapi.json` and `pnpm codegen`, probe tests.
3. For D1/D2: `fabric change` in a separate PR, then one migration issue per module, through the board.
4. Remove the project ADRs that were "ahead of the generator" (0057, 0058 and any made under U3) once the release
   carries them, and point the remaining text at the pack ADR.

## 7. Phase 4: project-only work (can start now, independent of the generator)

These sit in files the project owns, or are domain decisions. Each becomes an issue here, ordered by severity. Where an
item uses a building block of D10, it builds it here under U6.

**Security first:**
- **The RAG index holds extracted PDF text**, but the reason given on `[IndexesWhatEveryCallerMaySee]` ("every signed-in
  user may read a published course") does not hold for it: PDF content is otherwise served only to learners with a
  session (Editorial `CourseContentIndex`, `CourseContentPassages`). **Decided by the owner on 2026-12-09:** leave PDF
  text out of the index now.
  - **Already-indexed passages go too.** `CourseContentPassages` only decides what is indexed from now on. The index keeps
    the passages it holds, and `SearchPublishedAsync` returns them without checking their kind. The rollout therefore
    also removes the existing PDF passages, by re-indexing every published course or with a one-off removal.
  - **The search filters on the passage's kind as well**, so nothing indexed before the change is served.
  - The regression test starts from an index that already holds a PDF passage. Filtering the search by who may see a course follows only if the assistant must know PDF
  content, as a decision of its own.

**Only if the generator does not take it (`needs:decision` then):** D6 here.

**Bugs:**
- **Compliance:** `AssignCourse` and `MembershipEndedV1Consumer` race. The consumer's comment relies on a redelivery
  that only follows a failure. Take one advisory lock on (person, pharmacy) in both, or re-check in the same
  transaction.
- **Learning:** `LearningSessionStartedV1` can be lost. Mark and sweep it like `ContentCompleted`, until D6 takes over.
- **Editorial:**
  - The AI test draft and the AI content review have drifted apart: a whitespace-only PDF excerpt still gets questions.
  - `Chapters` and `Options` return the mutable lists.
  - A PDF of up to 50 MiB is read into memory before a parser slot is free.
- **Host agents:**
  - The run size limit counts unknown content as 0.
  - The body has no size limit.
  - The assistant's read tools skip `AssistantRun.Allows(pharmacy)`. Fixed by #684.
- **`ToNoContentHttpResult`** drops Retry-After. `RetryLater` is the project's own addition, so fix it in the project's
  own lines.
- **Frontend:**
  - `useTeamMatrix` keeps the previous pharmacy's data.
  - `isError` replaces pages that still have data.
  - Focus is lost after removing a chapter.
  - `RouterView` has no key.
  - Mutations invalidate with `toValue(versionId)`.
  - `useAssignCourse` does not refresh memberships.
  - `HomeTeamState` offers an action without the capability.
  - The 4xx retry is 1.3 upstream.
- **Tests:**
  - The project's own `?.` assertions (`AgentUiTests`, `Edge.Tests`).
  - Fixed sleeps used as proof that something did not happen.
  - 8 integration events have no wire test, and nothing checks that every event has one.

**Domain and architecture, in the modules:**
- **Assessment:**
  - The answer and unlock rules move into the aggregate.
  - A read side (an inline projection) replaces three full replays per start.
- **Compliance:**
  - The due-date, validity and quota rules move into the domain.
  - `RoleCapabilities` is no longer copied from Organisation: Organisation publishes capabilities, or a contract test
    holds the two tables equal.
- **Organisation:**
  - Error unions instead of a discard arm.
  - Membership states as types instead of nullable fields and `!`.
  - No `bool` in a command (`AccountEmail`).
- **Editorial:** queries project to DTOs (`To…DtoExpression()`) instead of loading aggregates with `pdf_text`.
  Organisation's member and invitation lists and Compliance's matrix get the same.
- **Duplication inside modules:**
  - Editorial:
    - the command-handler scaffold, about 20 handlers;
    - publish, republish and release, three times;
    - chapter and thumbnail uploads;
    - the two AI pipelines;
    - two strict JSON readers.
  - Organisation: four erasure-completed consumers.
  - Compliance: its consumers and the #284 rule.
  - Frontend: paging, pager, result wrapper, form fields, load failure, re-reading memberships.
- **Dead code:**
  - Assistant's `CanManage` probe and policy.
  - Editorial's `Rename` and `ToCourseVersionPublishedV2`.
  - The `TestFailedV1` sweep.
  - RabbitMQ remnants.
  - `FakeEmbeddingsServer.Hold`.
  - `AskTheModel`, after D9.

## 8. Issues

Created on 2026-12-09. Upstream issues are public and stand alone (U8). Project issues wait on them through
`## Depends on` (U9). None is labelled `agent:ready`: triage decides that.

**Upstream (smartsolutionslab/software-fabric):**

| Plan | Issue | Lane |
| --- | --- | --- |
| 0.1 Style rules of ADR 0057/0058 | software-fabric#914 | generator |
| 1.1 Workflow `permissions` | software-fabric#915 | ci |
| 1.2 Dispatcher `DoNotWrapExceptions` | software-fabric#916 | packs-backend |
| 1.3 `QueryClient` retry | software-fabric#917 | packs-frontend |
| 1.4 Assertions through `?.` | software-fabric#918 | packs-backend |
| D1 Union result | software-fabric#919 | generator |
| D2 Nullable absence | software-fabric#920 | generator |
| D3 C2 amendment: transition release and codemod | software-fabric#921 | generator |
| D4 Module registration with a hook | software-fabric#922 | generator |
| D5 Logging | software-fabric#923 | packs-backend |
| D6 Marten with Wolverine's outbox | software-fabric#924 | packs-backend |
| D7 Shared infrastructure | software-fabric#925 | packs-backend |
| D8 Architecture-test infrastructure | software-fabric#926 | packs-backend |
| D9 `AskTheModel` | software-fabric#927 | packs-backend |
| D10 Pack features, backend | software-fabric#928 | packs-backend |
| D10 Pack features, web | software-fabric#929 | packs-frontend |
| D11 Value objects in commands and queries | software-fabric#930 | packs-backend |
| D12 `…Identifier` | software-fabric#931 | packs-backend |
| D13 Mappings both ways | software-fabric#932 | packs-backend |
| D14 Every model type is a root of the primitives rule | software-fabric#933 | packs-backend |
| D15 C2 amendment: `fabric change --module` | software-fabric#934 | generator |
| U11 Report-only transition for rules existing projects cannot meet at once | software-fabric#935 | generator |
| D16 No service locator | software-fabric#936 | generator |
| D17 Primary constructors | software-fabric#937 | generator |
| D18/D19 Deconstruction, C# 13 to 15, analyzers | software-fabric#938 | generator |
| D20 Short arguments | software-fabric#939 | generator |
| Releases v0.12.0 to v0.15.0 (section 6) | software-fabric#940–#943 | ci |

**Here:**

| Plan | Issues |
| --- | --- |
| 0.2/0.3 Upgrade | #676 |
| Section 7, security | #677 (RAG and PDF text), #683 (agent-run limits), #684 (assistant tools) |
| Section 7, bugs | #678–#682, #685–#695 |
| Section 7, domain and architecture | #696–#707 |
| Section 7, web building blocks and dead code | #708, #709 |
| D9 | #710 |
| D1–D3: `fabric change`, then one per module | #711, then #712–#719 |
| D4 | #720 |
| D11–D14: the project's own rule first, then one per module | #721, then #722–#727, #729, #731 |
| D15 Catalog, Assistant | #728, #730 |
| D6 | #732 |
| D5 | #733 |
| D16 `ToolAccess` (own code, now), then the generated unit of work and DbContext | #734, #735 |
| D17–D20 per module | #736–#743 |
| D17–D20 shared code, test projects | #744, #745 |
| Upgrades to v0.13.0, v0.14.0, v0.15.0 (section 6) | #746, #747, #748 |

D4 is one issue rather than one per module: the move happens in the upgrade that brings it (phase 3).

## 9. Owner decisions (all taken on 2026-12-09)

| Decision | Outcome |
| --- | --- |
| D1 result style | A C# 15 union, `ApiError.ToProblem()` at the endpoint |
| D2 absence | `T?` for technical absence, state types for domain states, no `!` in `src/`, no sentinels |
| D3 migration path | Amend ADR-0016 C2: a transition release plus a codemod |
| D4 registration | A fluent `<Module><Layer>Module` with a partial hook the project owns |
| D5 logging | In the dispatcher and the consumers, with a personal-data guard |
| D6 event-sourced modules | Marten with Wolverine's outbox |
| D11 value objects | In commands and queries, bound with `TryParse`; an empty id answers 400 |
| D12 identities | `…Identifier` for the types only; properties keep their names |
| D13 mappings | Extension members in `*Mappings`, both ways; `To<Target>()` back |
| D14 primitives | In no model; only at the wire and in named plumbing |
| D15 Catalog and Assistant | `ddd`, `ddd-depth: strict`, `cqrs: logical`, through a module-scoped `fabric change` |
| Order | 0.1 (ADR 0057/0058 upstream) first, then one upgrade |
| RAG and PDF text | Out of the index now; a filtered search only by a later decision |
| D16 service locator | Dependencies through the constructor; `IServiceProvider` only in wiring, `Program.cs` and named infrastructure |
| D17 constructors | Primary constructors whose parameters initialize the members |
| D18 deconstruction | Deconstruction and patterns, enforced through the IDE analyzers |
| D19 C# 13–15 | The verified features in templates, with their analyzers |
| D20 arguments | At most three lines and no nested creation as an argument; `new()` with up to three simple arguments allowed |
| D17 guards | A constructor that guards stays classic; one that only assigns becomes a primary constructor |
| Release tracking | A release issue upstream and an upgrade issue here per release; project issues wait on the upgrade (section 6) |
| #699 role tables | Certification included; the roles and the grants of capabilities several modules name must agree |

D7–D10 and phase 1 are taken as proposed.

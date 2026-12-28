# 0055: The generated samples are removed

**Status:** Accepted (#507); extended to the Assistant module's probe and policy with #709, and to the `AskTheModel`
samples with #710, below. Makes a scoped exception to ADR 0027 point 4 (a released error code is never removed).
Narrows, for the seven modules this project has, the sentences of AGENTS.md ("Module sample (base)", "Authorization:
by role") and `docs/adr/fabric/backend-authorization-roles.md` that describe each module's sample, its
`<module>.manage` policy and its `permissions/manage` probe. Relies on ADR 0005 (the deployed realm is imported once)
and ADR 0041 (an erasure leaves an account holding a staff role alone).

## Context

- `fabric add-module` gave each module a `Sample` to rename or delete: `POST`/`GET /<module>/samples`,
  `GET /<module>/samples/{id}`, the probe `GET /<module>/permissions/manage` behind the policy `<module>.manage`
  (realm role `manager`), their DTOs in the OpenAPI document, two error codes each, and a table created by the
  migration `20261118000000_CreateSamples` (`samples`, or `sample_summaries` in the event-sourced Learning and
  Assessment).
- No page shows a sample any more (#504, #506), but the routes still answer on staging, and staging's databases have
  the tables, possibly with rows. AGENTS.md: once a database outside a developer's machine has the sample's table,
  remove it with a migration that drops the table, never by deleting the migration that created it.

## Decision

- **No sample in Organisation, Editorial, Certification, Compliance, Catalog, Learning and Assessment.** Every type
  and file named after the sample goes, with its unit and integration tests, the `CanManage` probe and its endpoint,
  except the event-sourced aggregate that reads Learning's and Assessment's stored events (below).
  The four routes answer `404`; the OpenAPI document names none of them and no `<Module>Sample` schema.
- **No `<module>.manage` policy.** `organisation.erase-persons` and `editorial.edit` stay. `<Module>PolicyNames` and
  `<Module>Policies` stay as files in every module, empty where nothing is left: the place AGENTS.md's "To add a
  permission" names, and one modify/delete conflict fewer per module on `fabric upgrade`. A role test that guarded
  only the sample policy (`<Module>RoleTests`) goes with it; the real policies keep their own role tests.
- **The tables are dropped by a migration of their own**, `DropSamples` (`DropSampleSummaries` in Learning and
  Assessment), generated with `dotnet ef migrations add` and applied by the MigrationRunner after
  `20261118000000_CreateSamples`, which stays untouched in every module and in every history. A fresh database
  creates the table, then drops it; staging applies only the drop. Rows are dropped with the table; nothing reads
  them.
- **Stored events stay readable (#507's review).** Learning and Assessment are event-sourced, and a stored event is never
  edited or removed, nor its type renamed without a Marten alias (AGENTS.md, "Module style: event-sourced" and "Event
  store: Marten"). So their `Sample`, `SampleIdentifier` (`SampleId` until fabric 0.14.0, #747), `SampleName` and
  `SampleCreated` stay in the Domain projects, with `Sample`'s `Apply`, and their unit tests (created, and loaded again from its events). Nothing else of the sample stays
  there: no endpoint, command, query, handler, store, projection or table, and no code creates a sample. Any
  `sample_created` event already in `learning.mt_events` or `assessment.mt_events` stays where it is and can still be
  read by its stream. The CRUD and DDD modules keep no sample type: their table is gone with its rows.
- **Error codes withdrawn with their endpoints.** The 14 codes `<module>.invalid-sample-name` and
  `<module>.sample-not-found` leave `web/app/src/i18n/error-codes.json`, and their texts and values leave the frontend
  catalogs. ADR 0027 point 4 keeps a released code; the exception here is that a code goes together with the only
  endpoints that could answer it, so no caller can receive it any more.
- **The realm role `manager` stays**, and `developer` keeps it: `StaffRoles.Manager` still makes an erasure leave such
  an account alone (ADR 0041), and tests sign in as `developer`. Only its description changes; the deployed realm is
  imported once (ADR 0005), so staging's description stays as it was.
- **AGENTS.md and `docs/adr/fabric/` are left as generated.** Their sentences about a module's sample, its
  `<module>.manage` policy, its `permissions/manage` probe and its `<Module>RoleTests` apply only to a module newly
  added by `fabric add-module`, until its author deletes the sample the same way.
- Out of scope: the `Queries/AskTheModel/` sample queries, and the realm role `manager` itself.

## Consequences

- `fabric upgrade` no longer conflicts on a sample file deleted here: `fabric.yaml` records the removal since #710.
- A module added later by `fabric add-module` comes with a sample; its author deletes it as this ADR does, with a drop
  migration once a shared database has its table.
- A client that still knew one of the 14 withdrawn codes never receives it again; the frontend's catalogs no longer
  carry them.
- Stored `sample_created` events stay in Learning's and Assessment's event stores, readable through the sample types
  those two Domain projects keep; nothing reads them.

## Amendment (#709): the Assistant's probe and policy go too

The `assistant` module came later (ADR 0059) with the probe `GET /assistant/permissions/manage` and the policy
`assistant.manage`. Only its own page asked the probe, to show an empty "Verwalten" heading, and nothing else named the
policy. Both go as they did in the seven modules above: the route answers `404` and leaves the OpenAPI document,
`AssistantPolicyNames` and `AssistantPolicies` stay as empty files, and `AssistantRoleTests`, which guarded only that
policy, goes with it. The probe answered no error code of its own.

## Amendment (#710): `fabric.yaml` records the removals, and the AskTheModel samples go too

- **The removals are recorded.** Since fabric 0.14.0, `fabric remove-sample <module> <sample>` removes a sample and writes
  `removed-samples` under the module in `fabric.yaml`; it also records one deleted by hand. The seven modules record
  `module-sample`, and no file of theirs changed. Never delete a sample by hand, and never edit the key.
- **`AskTheModel` goes from every module**, recorded as `ask-the-model`: the query, its handler, its two value objects and
  its test. No endpoint, agent or eval used it. The assistant and Editorial had deleted theirs already.
- **The sample types of Learning and Assessment stay**, with their tests and for the reason above. The command deletes
  them as part of the sample, so they were kept by hand. They are the project's own files from now on: an upgrade neither
  changes nor deletes them.
- **`20261118000000_CreateSamples` stays** in every module. The command keeps it by itself, since later migrations build
  on it.

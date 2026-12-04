# #595: A small demo catalog in the integration tests

Spec, plan and tasks for issue #595 (architect, phases 1 to 3). The seeder gets one more setting for tests alone,
`DemoSeeder:CatalogCourses`. `DemoSeederTests` passes it, and nothing else does. Staging, a local AppHost run and every
committed file keep the full catalog of 104 courses.

ADRs and guide sections this relies on:

- **0042** (demo data is seeded through the edge): the plan is data (`SeedPlan.Demo`); the seeder reads `DemoSeeder:*`,
  refuses bad settings with exit 2 naming the key and never its value; a second run looks up before it acts and creates
  nothing; the integration fixture switches the AppHost's seeder off and `DemoSeederTests` runs it twice as a process.
  This change amends its list of settings (task 4).
- **0056** (demo media are stock media downloaded at run time): `DemoSeeder:MediaMirror` is the precedent for a setting
  for tests alone. It is accepted only with the target Local, and the AppHost never sets it (a test pins that). Media are
  downloaded once, when a course first needs them, so a smaller catalog fetches only the media its courses name.
- **0053** and #590/#594: the receive log (`Service Bus delivered envelope …`), which measures the change.
- **AGENTS.md**: Argument guards (`Ensure.That`), Test discipline (red first), Integration tests (Aspire, one
  application per run), secrets (none are involved).

## 1. What is true today (verified at 3b3c043d)

- `Program.cs` runs `SeederRun.RunAsync(configuration, SeedPlan.Demo, …)`. `SeedPlan.Demo` holds the four courses of
  #457 (`Topic` null) and the 104 courses of `demo-catalog.json` (`DemoCatalog.Load()`, each with a `Topic`), plus the
  whole media manifest as `Media`. `SeederRun` reads the settings (`SeederSettings.TryRead`), checks `/api/config.json`
  (`TryAccept`), then calls `Seeder.SeedAsync(plan, …)`.
- `Seeder.SeedAsync` runs three passes. In the third pass every course with a `Topic` is published, version 1, and the
  scenarios on catalog courses are driven. `SeedPlan.Demo` has no such scenario: all 13 name the four courses.
  `CheckMedia` validates the whole manifest and checks that every medium the plan names is in it.
- Every catalog course has one text chapter, one video chapter and a thumbnail. The 104 courses use 26 videos and 26
  images between them. Courses 1 to 3 of `demo-catalog.json` use `pexels-*-30085060`, `pixabay-*-34730` and
  `pexels-*-30085060` again. `MediaLibrary` downloads an item once per run and keeps it.
- `SeederSettings.TryRead` reads `MediaMirror` only with the target Local and a loopback URL. Otherwise it refuses with
  `Demo data: the settings were refused: DemoSeeder:MediaMirror is a setting for tests alone: …` and exit 2.
- `DemoSeederTests.Seeding_twice_leaves_the_counts_of_the_first_run` expects these counts:
  - `Versions` 109: 4 first versions, Hygiene's second version and 104 catalog courses;
  - `CatalogTitles` 108;
  - 52 distinct mirror requests;
  - the rest (pharmacies, members, matrix, 10 certificates, 29 mails) comes from the four courses' scenarios alone.
  The test passes the AppHost's run-mode settings plus `MediaMirror`, through `DemoSeederProcess` as environment
  variables.
- `AppHostDemoSeederTests.The_AppHost_never_sets_the_media_mirror` pins that the AppHost's `demo-seeder` resource has no
  `DemoSeeder__MediaMirror`. `.github/workflows/demo-seed-staging.yml` sets only the staging keys listed in ADR 0042.
- The seeder finds a course by reading `/editorial/course-versions` page by page, 100 at a time (`EdgeClient.AllAsync`).
  No unit test seeds more than 100 versions. Today only the integration test, with its 109 versions, makes a second run
  find a course on page 2.
- `tests/Integration.Tests/shard-weights.txt` gives `DemoSeederTests` 50. The `ci.yml` matrix has three shards.

## 2. Decision: A, a test-only limit on the catalog

`DemoSeeder:CatalogCourses = n` seeds the four courses of #457 and the first `n` catalog courses of
`demo-catalog.json`. The test passes `3`.

**Why A proves what the test is for.** The test's point is that a second run creates nothing and leaves every count of
the first. All of that still holds with three courses:

- The catalog pass still runs, with the same `CourseSeeding.EnsureAsync`, the same lookup and the same media uploads,
  for each course it seeds. The 101 courses it drops add no new code path, only more of the same.
- Three courses cover both media pairs, and one course reuses media an earlier course downloaded.
- Every count that crosses modules is unchanged. Members, matrix states, certificates and mails come from the four
  courses' scenarios, which are all still seeded. Catalog titles still cross Editorial, then Service Bus, then Catalog.
- One thing is lost: a second run that finds a version on page 2 of Editorial's list. Task 1 moves that proof into
  the seeder's unit tests (101 courses against the fake edge, which pages like the real one). Those tests are faster and
  never touch Service Bus.

**Why not B.** A shard of its own costs a fourth full application start in every CI run, about 10 minutes of runner
(#519). It also keeps a 104-course seed that reads 2 minutes of backlog as a failure (#592, `CatalogTitles … was 89`).
Moving the test would keep that load in CI, only out of the other tests' way.

**Staging and local runs stay full:**

- The setting is accepted only with the target Local. With Staging it is refused with exit 2, as `MediaMirror` is.
- No committed file sets it: not `appsettings.json`, not the AppHost, not a workflow.
- The AppHost never passes it, and a new pin test says so.
- Without the setting the plan is `SeedPlan.Demo` unchanged.

## 3. The change

### 3.1 `SeederSettings` (src/DemoSeeder/SeederSettings.cs)

- A new last parameter, `int? CatalogCourses`, which is null when the key is unset or blank (`Value` already treats a
  blank value as unset).
- It is read after `MediaMirror` and follows these rules:
  - With the target Staging, any value is refused:
    `Refused("CatalogCourses", "is a setting for tests alone: it is accepted with the target Local only")`.
  - Otherwise the value must parse with `int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, …)` and be
    at least 1. If not, it is refused:
    `Refused("CatalogCourses", "must be a whole number of at least 1")`.
  - The Staging check comes first, so a staging run never learns whether the value would have parsed. Neither refusal
    names the value.
- The doc comment names the setting beside `MediaMirror`.

### 3.2 `SeedPlan.WithCatalogCourses` (src/DemoSeeder/SeedPlan.cs)

```csharp
/// <summary>The plan with the first <paramref name="count"/> catalog courses alone (#595, tests only): the courses without a topic, every one of them, and the scenarios on the courses it keeps.</summary>
public SeedPlan WithCatalogCourses(int count)
```

- The guard is `Ensure.That(count).AtLeast(1)`.
- `Courses` becomes the courses with `Topic is null` in their order, followed by `Courses.Where(Topic is not null).Take(count)`.
  A count above the catalog keeps every course.
- `Scenarios` keeps those whose `Course` is still a title in `Courses`.
- `Media` is unchanged. The whole manifest is still validated, and only the media the kept courses name are fetched.
- The rest of the plan is unchanged (`this with { … }`).

### 3.3 `SeederRun` (src/DemoSeeder/SeederRun.cs)

Once `TryAccept` has accepted the edge, and only when `settings.CatalogCourses` is set, the run does two things:

- It prints `Demo data: seeding {kept} of the {total} catalog courses (DemoSeeder:CatalogCourses).`, where `kept` and
  `total` count the courses with a `Topic`, after and before the limit.
- It seeds `plan.WithCatalogCourses(n)` instead of `plan`.

Without the setting, nothing is printed and nothing changes.

### 3.4 The integration test (tests/Integration.Tests/DemoSeederTests.cs)

- `SettingsAsync` stays as the AppHost's settings. The test adds `settings["DemoSeeder:CatalogCourses"] = "3"` beside
  the mirror, with the comment "Three catalog courses, not 104: the full catalog's events back up the shard's one Service
  Bus emulator (#595)".
- The expected counts change as follows:
  - `Versions` 8, "Four first versions, the Hygiene's second and the first three catalog courses of #505."
  - `CatalogTitles` 7.
  - Mirror requests 4, "The first run took the two videos and two images the three catalog courses use from the mirror,
    each once."
  - `first.Output.ShouldContain("Demo data: seeding 3 of the 104 catalog courses")`.
- The class's summary says the catalog is limited to three courses, and why.
- `shard-weights.txt` stays as it is, so the before and after runs plan the same shards. The PR reports the test's new
  time. Refreshing the weights is left to the file's own rule ("when one shard runs much longer than the others").

### 3.5 Docs

- ADR 0042: the status line gains "Amended by #595: the test setting `CatalogCourses`".
- ADR 0042: the settings bullet reads "… and for tests alone `MediaMirror` (ADR 0056) and `CatalogCourses` (#595: the
  first n catalog courses, accepted with the target Local alone; only `DemoSeederTests` sets it, so its events do not
  back up the shard's Service Bus emulator)".
- ADR 0056 is not changed.

## 4. Measuring before and after

Each run uses the same machine and the same command. Both commands need a Release build (`dotnet build build.proj -c
Release`) and Docker:

```bash
bash .github/scripts/integration-shard.sh run 3 3 /tmp/cov-595 2>&1 | tee shard3-<before|after>.log
python3 /tmp/claude-0/-home-user-pharma-training/03a0ac0a-a4b3-5291-9de9-21f7f153aa82/scratchpad/redeliv.py shard3-<before|after>.log
```

- **Before** runs on `21860b49` (main, the branch's base). **After** runs on the branch head once tasks 1 to 3 are
  green. Shards 1 and 2 are run once after, as the reference level.
- The script reads every line with `Service Bus delivered envelope <id> (<type>) at <received> through
  asb://topic/<topic>/<subscription>: message …, enqueued <time>, delivery <n>`. It prints:
  - the receipts;
  - the redeliveries (delivery > 1);
  - for first deliveries (delivery 1), the delay `received − enqueued` as median, p99 and max, and how many are above
    10 s.
- If the scratchpad copy is gone, those four lines are the whole method.
- **Done when** shard 3 after has no first delivery above 10 s, and its max first-delivery delay is at most 2 s. Shards 1
  and 2 measured 0.5 and 0.6 s, so 2 s leaves headroom for one noisy run. The receipt count should fall well below
  9313. Quote all three shards' lines under `## How it was verified`, with the issue's before numbers beside them.
- If shard 3 still has late first deliveries after the change, do not tune further in this issue. Escalate with
  `needs:decision` and quote the numbers, together with the topics of the late lines (`grep 'delivery 1' | awk` on the
  `through` field).

## 5. Tasks

Each task is one commit (scope `seeder` or `integration`). Tasks 1 and 3 are red first. Their failing output goes under
`## Tests observed failing`, and the pins that arrive green go under `## Tests observed passing before the change`.

### Task 1: the seeder's tests (red)

**Plan helper.** Add `Plans.WithCatalog(int catalogCourses)` in `tests/DemoSeeder.Tests/Plans.cs`. It returns
`WithMedia(...)`'s shape with these courses:

- `Plans.Course`, text only, with `Topic` null;
- `catalogCourses` video courses `Demo: Katalogkurs 1…n`, each with `Topic = "Testthema"`, the video and the thumbnail.

**New file `tests/DemoSeeder.Tests/CatalogLimitTests.cs`.** Every run serves the media through `Plans.ServeMedia`.

1. `A_catalog_limit_seeds_every_course_without_a_topic_and_the_first_catalog_courses_alone`: `WithCatalog(3)` with
   `CatalogCourses=2`. The test expects:
   - exit 0;
   - `App.Api.Versions` titles to be exactly `Plans.Course`, `Katalogkurs 1` and `Katalogkurs 2`;
   - the output to contain `Demo data: seeding 2 of the 3 catalog courses (DemoSeeder:CatalogCourses).`

   Expected red: `harness.App.Api.Versions … should be … but was [… "Demo: Katalogkurs 3" …]`.
2. `A_second_run_with_the_same_limit_creates_nothing`: the same plan and setting, run twice. The second run should exit
   0, print `Demo data: 0 created` and issue no write to the edge. Expected red: the same assertion as test 1 fails on
   the first run's versions.
3. `A_catalog_limit_is_refused_with_the_target_Staging` (Theory `"1"`, `"3"`, `"many"`): `StagingSettings.Build` with
   the key set. The test expects exit 2, the output to contain `DemoSeeder:CatalogCourses`, and no request to the edge.
   Expected red: `exitCode should be 2 but was 0`.
4. `A_catalog_limit_that_is_not_a_whole_number_of_at_least_1_is_refused` (Theory `"0"`, `"-1"`, `"+2"`, `"1.5"`,
   `"three"`): Local settings. The test expects exit 2, the key named and the value not named. Expected red:
   `exitCode should be 2 but was 0`.
5. `Without_a_catalog_limit_every_catalog_course_is_seeded`: `WithCatalog(3)` without the key. The test expects all four
   titles and no `seeding … of the` line. This is a pin and arrives green.

**`tests/DemoSeeder.Tests/CatalogPlanTests.cs`.** Add
`The_demo_plan_limited_to_three_catalog_courses_keeps_the_four_and_the_first_three_of_the_catalog`. It expects
`SeedPlan.Demo.WithCatalogCourses(3).Courses` to be the four, then `DemoCatalog` courses 1 to 3, with `Media` and
`Scenarios` unchanged. Expected red: `CS1061: 'SeedPlan' does not contain a definition for 'WithCatalogCourses'`.

**`tests/DemoSeeder.Tests/IdempotencyTests.cs`.** Add
`A_second_run_finds_courses_past_the_first_page_of_versions_and_creates_nothing`. The plan is `OnePharmacyOneCourse()`
with 101 text courses `Demo: Kurs 001…101` and no scenarios, seeded twice. The second run exits 0, prints
`Demo data: 0 created` and issues no write to the edge. This takes over the page-2 proof that the integration test
gives up. It is a pin and arrives green.

If the fake application's speed brings the run near `SeederHarness.WallClockLimit`, use one chapter per course.

### Task 2: the setting (green)

Make the changes in §3.1 to §3.3. Every test of task 1 passes without being edited, and so do the seeder's existing
tests (`dotnet test --project tests/DemoSeeder.Tests/DemoSeeder.Tests.csproj`).

### Task 3: the integration test uses it (red, then green)

1. In `DemoSeederTests`, first change only the expectations of §3.4 (8, 7, 4 and the `seeding 3 of the 104` line), and
   run the class:
   `dotnet test --project tests/Integration.Tests/Integration.Tests.csproj -c Release --no-build --filter-class SmartSolutionsLab.PharmaTraining.Integration.Tests.DemoSeederTests`.
   Expected red: `The first run's output should contain "Demo data: seeding 3 of the 104 catalog courses"`, or
   `counts.Versions should be 8 but was 109`.
2. Then add the `DemoSeeder:CatalogCourses = "3"` line and run again. It is green.
3. In `tests/Integration.Tests/AppHostDemoSeederTests.cs`, add `The_AppHost_never_limits_the_demo_catalog`, written
   like `The_AppHost_never_sets_the_media_mirror`. It asserts
   `environment.Keys.ShouldNotContain("DemoSeeder__CatalogCourses", "A local run seeds the whole catalog.")`. This is a
   pin and arrives green.

### Task 4: docs and measurement

- Amend ADR 0042 as §3.5 says, and update the class summaries named in §3.
- Run §4's before and after measurement and put it in the PR.
- Check that no committed file sets the key besides the test and the seeder's own tests:
  `grep -rn "CatalogCourses" --include=*.json --include=*.yml --include=*.cs src .github`.

## 6. Open questions

None. The issue leaves the choice between A and B to the architect (§2). This spec fixes the setting's name, values
and refusals, and the acceptance level for "the level of shards 1 and 2" (§4).

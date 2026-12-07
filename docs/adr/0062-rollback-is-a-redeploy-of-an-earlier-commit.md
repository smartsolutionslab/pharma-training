# 0062: Rollback is a redeploy of an earlier commit

**Status:** Accepted (owner, B12 on #114, 2026-11-21; written for #451). The steps below are to be tried against staging
(#451); what production adds is checked once #129 has deployed it.

## Context

- `deploy.yml` deploys the whole application from the one AppHost (ADR 0005): every Container App gets a new revision,
  each service's `migrations` init container brings its database forward first, and Keycloak imports its realm once
  (B10 on #114).
- The owner decided B12 on #114: a rollback redeploys an earlier commit; migrations are never reverted; data comes back
  only by a point-in-time restore; and from then on every migration is expand and contract, compatible with the release
  before it, so a release can run against the schema of the one after it. ADR 0005 records the last part, and
  README "Roll back" the commands. What a rollback does to the realm and to messages in flight was not written down.
- Container Apps keeps a deployed app's earlier revisions listed. In single-revision mode one is active; `az containerapp
  revision copy` makes a new revision from an earlier one, for one app.

## Decision

- **A rollback is a deploy.** It runs `deploy.yml` at an earlier commit, through the same jobs, checks and approvals as
  any deploy: staging first, then production after a reviewer other than the one who started the run approves
  (`DeployWorkflowDeploysStagingThenApprovedProduction`). The commit is reached through a `deploy/<name>` tag, the only
  refs besides `main` the environments deploy from (`check-deploy-environments.sh`, #278); nothing deploys from a branch.
  The commit must already contain `deploy.yml`.
- **Migrations are never reverted.** The earlier release's `migrations` init containers find every migration they know
  applied and start the release against the newer schema. Expand and contract (ADR 0005) makes every release compatible
  with the one before it, not with every earlier one: when A reads a column, B stops reading it and C drops it, each
  migration is expand and contract and yet A cannot run against C's schema. So a rollback may go back only as far as no
  contracting migration since (one that drops, renames or changes what exists) removes something the target still
  reads; step 1 lists them, and one there means the release before it is as far back as the rollback goes, or it rolls
  forward instead.
- **Data comes back only by a point-in-time restore** into a new Flexible Server (README "Roll back"), which is a change
  of its own, never part of a rollback.
- **Keycloak keeps its realm.** `--import-realm` skips a realm that exists, so a rollback changes no client, role or
  mapper, whether the realm file or a person changed it (B10); a client a later release needs stays, harmlessly. Keycloak
  migrates its own schema forward when its version changes and refuses to start an older version against it: a rollback
  never goes back across a change of Keycloak's image (`src/AppHost/keycloak`, `KeycloakPublishing.cs`).
- **Messages in flight are kept, not lost, in one of two places.** A service listens on its subscription of each topic
  it has a consumer for, by convention (`src/Host/Wiring/Messaging.cs`). An event of a type the earlier release knows
  no consumer for at all stays on its subscription in Service Bus, unread, because nothing listens there; the rolled
  forward release reads it, within the subscription's time to live. An event that reaches a listener whose release has
  no handler for its type is dead-lettered on arrival (`UnknownMessageBehavior.DeadLetterQueue`) into the service's
  `wolverine_dead_letters`, and replayed (`replayable = true`) once the release that handles it is back. A topic,
  subscription or app that only the newer AppHost declares stays in Azure until a later deploy declares it again or
  someone removes it.
- **One app at once** is the exception: `az containerapp revision copy` from an earlier revision of that app, for a
  fault confined to it, when a whole redeploy would take too long. The next deploy replaces it. It goes through no
  approval, so it is for an operator who may change the environment, and recorded on the issue that needed it.

## Steps

`<rg>` is the environment's `AZURE_RESOURCE_GROUP`. `<deployed>` is the commit the environment runs, and `<commit>` the
release to go back to, both commits a successful deploy ran: `gh api
"repos/<owner>/<repository>/actions/workflows/deploy.yml/runs?status=success&per_page=10" --jq '.workflow_runs[] |
"\(.head_sha) \(.created_at) \(.head_branch)"'` (the newest is `<deployed>`; staging and production may differ, so read
the run that deployed the environment you roll back).

1. **Can it go back that far?** Compare `<commit>` with `<deployed>`, never with `main`, which may hold what no
   environment runs yet. No migration added since may contract what `<commit>` still reads, and Keycloak's image, tag or
   pinned digest may not have changed:

   ```bash
   git diff --name-only --diff-filter=AM <commit>..<deployed> -- 'src/Modules/*/*.Infrastructure/Migrations/*.cs' \
     | grep -v -e '\.Designer\.cs$' -e 'ModelSnapshot\.cs$' \
     | while read -r f; do
         awk '/override void Up\(/ { up = 1 } /override void Down\(/ { up = 0 } up' "$f" \
           | grep -qE 'Drop(Column|Table|Index|ForeignKey|PrimaryKey)|Rename(Column|Table|Index)|AlterColumn|Sql\(' && echo "$f"
       done
   git diff --stat <commit>..<deployed> -- src/MigrationRunner src/BuildingBlocks/Persistence src/BuildingBlocks/Rag
   git diff <commit>..<deployed> -- src/AppHost/Wiring/KeycloakPublishing.cs | grep -E '^[-+].*const string (Image|Tag|PinnedImage)'
   ```

   The first lists every migration since whose `Up` drops, renames or changes something, or runs SQL of its own (its `Down` always drops what it made, so only `Up` is read): read each
   one, and if it takes away what `<commit>` reads, `<commit>` is too far back. The second lists changes to what creates
   roles, schemas and vector tables outside the migrations: read them the same way. The third answers nothing when
   Keycloak's image is the same, digest included.
2. **Deploy it**, as someone the tag ruleset lets create `deploy/*` tags:

   ```bash
   git tag deploy/rollback-<yyyymmdd> <commit>
   git push origin deploy/rollback-<yyyymmdd>
   gh workflow run deploy.yml --ref deploy/rollback-<yyyymmdd>                     # staging
   gh workflow run deploy.yml --ref deploy/rollback-<yyyymmdd> -f production=true  # staging, then production
   ```

3. **Check it runs.** Every app's active revision is the new one, and X1 passes against it (x1-staging starts on its
   own only after a deploy on `main`, so start it at the tag):

   ```bash
   az containerapp revision list -g <rg> -n host --query "[?properties.active].name" -o tsv
   gh workflow run x1-staging.yml --ref deploy/rollback-<yyyymmdd>
   ```

4. **Look at what waits**, in both places. In each module's database ("Operators inside the network" in the README):
   `SELECT message_type, count(*) FROM wolverine.wolverine_dead_letters WHERE NOT replayable GROUP BY message_type;`.
   On Service Bus, the subscriptions nothing reads while the earlier release runs:

   ```bash
   NS=$(az servicebus namespace list -g <rg> --query "[0].name" -o tsv)
   for topic in $(az servicebus topic list -g <rg> --namespace-name "$NS" --query "[].name" -o tsv); do
     az servicebus topic subscription list -g <rg> --namespace-name "$NS" --topic-name "$topic" \
       --query "[?countDetails.activeMessageCount > \`0\`].{topic:'$topic', subscription:name, waiting:countDetails.activeMessageCount}" -o tsv
   done
   ```

   Keep both; after rolling forward the subscriptions are read again, and the dead letters are replayed.
5. **Roll forward** with an ordinary deploy of `main` once it is fixed, then replay what step 4 found
   (`UPDATE wolverine.wolverine_dead_letters SET replayable = true WHERE message_type = '<type>';`) and delete the tag
   (`git push origin :deploy/rollback-<yyyymmdd>`).

## Consequences

- A rollback takes as long as a deploy, and production's still waits for its reviewer.
- Expand and contract is what makes a rollback possible: a pull request whose migration drops or renames what the
  release before it reads is a release that cannot be rolled back, and says so.
- A rollback across a Keycloak upgrade is impossible; such an upgrade is tried on staging first and rolled forward only.
- Events of the newer release wait in dead letters while the earlier release runs, and their consumers' effects arrive
  late, after the replay.
- `fabric upgrade` does not touch this ADR.

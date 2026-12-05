# 0053: Deployed messaging runs on Azure Service Bus

**Status:** Accepted (#532). The owner decided the transport on #498 (2026-12-01): Azure Service Bus Standard, with the
emulator locally. They decided how to make the change on #532 (2026-12-01): by hand, from fabric's own pack. It
supersedes ADR 0011 (each service has a broker user of its own) once step 5 below is merged. Until then the interim
broker of #531 (RabbitMQ without a volume) carries staging's events.

## Context

- Staging's RabbitMQ never ran on Container Apps. Its data volume is Azure Files (SMB), which cannot hold the Erlang
  cookie's `0600`. #531 runs it without a volume. That broker is volatile: messages its queues held are lost on a restart.
- Running a broker ourselves also costs ADR 0011's machinery: a user and a password per service, derived in
  `deploy.yml` from `MESSAGING_SERVICES_KEY`, definitions imported by an entrypoint of our own, and permission patterns
  checked by tests.
- `backend.bus.transport` is a choice fabric records (`fabric.yaml`). Fabric 0.10.0's catalog offers
  `azure-service-bus` (`packs/backend/bus/transport/azure-service-bus`, tier supported). But `fabric change` refuses
  it: only presentation choices may change after generation (fabric's ADR-0016 C2), and a transport is a protocol the
  project's code builds on.

## Decision

- **Azure Service Bus Standard, one namespace per environment** (staging, production). Production stays on Standard,
  not Premium: Premium's private endpoints and dedicated capacity cost far more than this application needs. Standard
  is reached over its public endpoint, with Entra ID alone.
- **No secrets.** Local (SAS) authentication is disabled on the namespace (`disableLocalAuth`). Each service reaches it
  with its Container App's managed identity. The broker's users and passwords go, and so do `MESSAGING_USERNAME`,
  `MESSAGING_PASSWORD` and `MESSAGING_SERVICES_KEY`.
- **Least privilege per module, found by convention.** `MessagingTopology` already derives, from each module's code,
  the integration events it publishes and those it consumes. From it:
  - a module's identity gets *Azure Service Bus Data Sender* on the topic of each event it publishes;
  - it gets *Azure Service Bus Data Receiver* on its own subscription to each topic it consumes, named after the module.

  No module may send to a topic it does not publish, or read another module's subscription. Nothing lists modules.
- **The integrity of event types (ADR 0011's D5) rests on the topic, not on a sender's identity.**
  - Service Bus tells a receiver nothing it vouches for about who sent a message: there is no counterpart of
    RabbitMQ's checked `user_id`.
  - Wolverine still dispatches by the `message-type` the sender sets. So *Data Sender* on its own topics alone would let
    Organisation put a message typed as Editorial's `CourseVersionPublishedV1` on its own `MembershipStartedV1` topic,
    and that topic's subscribers would handle it.
  - Each topic carries exactly one event, and each subscription listens to exactly one topic. So a service refuses, and
    dead-letters at once as D5 does, any envelope from Service Bus whose `message-type` is not the event of the topic it
    arrived through.
  - With the role assignments above, a module can then put only its own events into circulation. That is what D5
    guaranteed.
  - `BrokerPublishers`, `PublisherEnvelopeMapper`'s `user_id` header and `Messaging:Publishers` give way to that check
    (step 3). Its tests replace `BrokerPublisherIntegrityTests` (step 4).
  - The emulator has no RBAC: there the check still holds the message type to the topic, but any client may send to any
    topic.
- **Entities come from the deployment, not from the services.** Creating a topic or subscription needs the *Manage*
  right, which no service should hold. Published, the AppHost declares every topic and subscription in the Bicep, from
  `MessagingTopology`. Wolverine's `AutoProvision` stays for the emulator alone, where the services create what they
  need as fabric's pack does. A subscription that exists without a consumer, or a consumer without its subscription,
  fails a test of the published model. Run mode may declare the same entities through Aspire
  (`AddServiceBusTopic`, `AddServiceBusSubscription`), so the integration tests meet the entities Azure will have. If
  it does, `AutoProvision` is off everywhere; step 2 decides, by whether Wolverine's entity names can be derived in
  the AppHost.
- **Topology as fabric generates it.** One topic per integration event, and one subscription per consuming module
  (`Messaging:Subscription`, the module's name), with Wolverine's topic-and-subscription conventional routing. Events
  between modules of one host stay on durable local queues, as now (docs/adr/0004). Dead letters stay in
  `wolverine.wolverine_dead_letters`, not in Service Bus's dead-letter sub-queue.
- **Locally and in the integration tests, Aspire's Service Bus emulator** (`AddAzureServiceBus("messaging").RunAsEmulator()`),
  with `messaging-management` for its management port, exactly as fabric's pack writes it.
- **By hand, from fabric's pack.** Each change follows what fabric 0.10.0 writes for `azure-service-bus`. That output
  was produced by generating this project's choices twice, with `rabbitmq` and with `azure-service-bus`, and diffing
  the two: `AGENTS.md`'s transport section, `docs/adr/fabric/`, the package versions and references, the AppHost
  resource and host wiring, and `src/Host/Wiring/Messaging.cs`. What fabric does not write (identities, RBAC, entities
  in Bicep, deploy secrets) is this project's own.
- **`fabric.yaml` keeps `backend.bus.transport: rabbitmq`.** Fabric's choices are not edited by hand. A
  `fabric upgrade` therefore merges the RabbitMQ pack's output into files that no longer hold it. The person running
  it resolves those parts by hand, keeping Service Bus.

## The steps, one pull request each, red first

Steps 2 and 3 land in one pull request. The AppHost's emulator and the hosts' Service Bus transport only work together:
either alone stops every integration test that crosses the broker.

1. This ADR.
2. **AppHost.**
   - Run mode: the emulator, replacing RabbitMQ, with `messaging-management` and `Messaging__Subscription` per service.
   - Published: the namespace (Standard, local auth off) and every topic and subscription from `MessagingTopology`.
   - The Data Sender and Data Receiver role assignments per module's identity.
3. **Host messaging.**
   - `WolverineFx.AzureServiceBus` with topic-and-subscription conventional routing, and the managed identity when
     published.
   - No system or response queues, which would need *Manage*.
   - `BrokerPublishers` and the envelope mapper are kept or replaced as the transport needs.
4. **Tests and rules.** The integration tests run against the emulator. The RabbitMQ-only tests go (broker users,
   entrypoint, permission patterns, bindings), replaced by tests of the published entities and role assignments.
5. **Deploy.** The messaging secrets go from `deploy.yml`, `publish.yml` and the README, and ADR 0011 is marked
   superseded. After the deploy, staging's services connect to the namespace and an integration event crosses it.

## Consequences

- No broker of our own to run, patch or keep alive, and no broker password anywhere.
- Service Bus Standard bills per operation, plus a base charge per namespace. Our volume is small. Wolverine's
  polling of its subscriptions is part of that count.
- **The emulator is for development and tests only** (its licence, fabric's ADR).
  - It holds at most 50 queues and topics together. With one topic per integration event, that is room for about
    45 events. The project has fewer today; a test fails before it outgrows the emulator.
  - With its SQL Server it takes about 2.7 GB of images and 2 GB of memory, and about half a minute to become healthy.
  - SQL Server has no arm64 image, so on Apple Silicon it runs under emulation (Rosetta in Docker Desktop). The README
    says so.
- A new consumer or a newly published event changes the Bicep, through `MessagingTopology`, so it reaches Azure with
  the deploy that ships it. A service started before its entities exist fails at startup, not silently.
- Moving off the generator's transport costs a hand-merged `fabric upgrade` for these files, until fabric marks the
  transport changeable or this project records `azure-service-bus` through a fabric command that allows it.

## Amendment (#532, steps 2 to 5): as built

Steps 2 to 5 land in one pull request. Once the transport changes, the RabbitMQ-only tests and the deploy's messaging
secrets have nothing left to test or set, so leaving them for later pull requests would break main in between.

- **Entities from the AppHost in both modes.** Run mode declares the same topics and subscriptions as the Bicep
  (`AddServiceBusTopic`, `AddServiceBusSubscription`). Wolverine's `AutoProvision` is off everywhere, so the integration
  tests meet exactly the entities Azure will have.
- **No management address, not even the emulator's.** Fabric's pack passes `messaging-management`; this project passes
  none.
  - A service makes no management request at all: it creates no entity and checks none (`TopicIsExternallyOwned`), and
    Wolverine's system queues are off.
  - Without the address, a management request would fail against the emulator just as it would 401 in Azure, where no
    service holds *Manage*. So the integration tests show that no service needs it.
  - On a deployed service, a start-up `401` or `UnauthorizedAccessException` from Service Bus therefore points at a
    missing role, not at a missing entity (README, check 5).
- **A topic nobody consumes yet.**
  - The emulator refuses to start with a topic that has no subscription; Azure accepts one.
  - In run mode alone, each such topic gets the subscription `unconsumed`. Its messages live five minutes and no one
    reads them.
  - The topic itself stays, so the publisher's sends succeed rather than retrying from its outbox without end.
- **Dead letters stay Wolverine's.**
  - Every subscription listener has the durable inbox (`UseDurableInboxOnAllListeners`). A message is stored in the
    service's inbox and completed on Service Bus before any consumer runs.
  - A message given up on is dead-lettered into `wolverine.wolverine_dead_letters`, never into a subscription's
    `$DeadLetterQueue`. So is one the check below refuses.
  - `BrokerPublisherIntegrityTests` and `PersonErasureTests` read the dead letters from the table.
  - **The one exception: the inbox cannot store the message.** Wolverine's system queues stay off, since their reply
    queue is named per node and no service may create a queue. So a message the listener cannot put in the inbox (its
    database is down) is requeued by sending a copy to the event's topic, which the consumer's role refuses in Azure.
    The original then stays locked until its lock lapses, and Service Bus delivers it again. Each module's subscription
    is delivered up to 20 times (the emulator's limit of 10 in run mode), which rides out about 20 minutes of outage at
    the default one-minute lock. After that the message lands in the subscription's own `$DeadLetterQueue`, and the
    README says how to send it back ([owner decision, 2026-12-02](https://github.com/smartsolutionslab/pharma-training/pull/537#issuecomment-7349602461)).
- **The check of D5, as built.**
  - `EventTopics.RefusalOf` refuses, before every consumer, an envelope whose type is not the event of the topic named
    in its listener's address (`asb://topic/<topic>/<subscription>`).
  - `IncomingEnvelopeGuard` wraps Wolverine's Service Bus mapping and keeps what ADR 0011's mapper did besides the broker
    user:
    - a type that is no module's event in JSON is replaced by one no handler has;
    - an unreadable message is refused under its sender's id rather than retried without end;
    - a control character in the sender's `source` is escaped before it reaches a text column (#230, #232, #338).
- **Images by digest.** The emulator 2.0.1 and its SQL Server, `2022-CU27-GDR2-ubuntu-22.04`, are pinned by their index
  digests, as the broker was (#445). Aspire's own SQL Server tag, `2022-latest`, moves with every update. A digest pins
  what runs but cannot keep it published: on 2026-12-05 Microsoft withdrew `2022-CU28-ubuntu-22.04`, the first pin, and
  its digest answered 404, so the pin moved to what `2022-latest` named then.
- **Where the publisher proof holds, and where it does not.**
  - Under RabbitMQ, the proof that an event came from its own module was the AMQP `user_id`, and the broker enforced it
    in run mode and in the integration tests as well.
  - Now it is RBAC alone, and only in a deployment. The emulator gives every service its root key, so no live test can
    show that a service is refused a send to another module's topic. `AppHostServiceBusTests` pins the role assignments
    in the published Bicep instead, and the topic check above still refuses a forged type in every mode.
  - Standard is reached over its public endpoint. Microsoft Entra ID, through the managed identities and their roles, is
    the only barrier in front of the namespace; there is no network one.
- **Keys for the emulator alone.** A host refuses a connection string that carries a key unless it is the emulator's
  (`UseDevelopmentEmulator=true`), so a published service never starts on a key, whatever the namespace allows.
- **Owner decisions on review (2026-12-02, on #532).**
  - Standard's 256 KB message limit: a course version's content travels by claim check (#547), and Editorial stops
    sending the older events that still embed it (#553). #532 is not deployed to Azure before both have merged.
  - The switch itself is drained first, by the README's "Switch messaging from RabbitMQ to Service Bus".
    `RabbitMqOutboxCutover` in the MigrationRunner is a backstop for outgoing envelopes, not a migration of the inbox
    or the dead letters, which a new host refuses as not having come through their event's topic.
  - A message the inbox cannot store is redelivered up to 20 times, then dead-lettered natively; the edge stays closed
    after the deploy until every service runs its new revision (two-phase deploy). Both recorded on #537:
    https://github.com/smartsolutionslab/pharma-training/pull/537#issuecomment-7349602461.

## Amendment (#596): listeners prefetch one receive batch

- **What.** Every Service Bus listener prefetches 20 messages, Wolverine's receive batch (`serviceBus.PrefetchCount(20)` in `src/Host/Wiring/Messaging.cs`; pinned by `MessagingStartupTests.A_service_prefetches_one_receive_batch_on_every_listener`).
- **Why.** With prefetch 0, each receive grants the link credit for 20 messages, and a partial batch leaves the rest open. A message the broker sends onto that credit arrives while no receive call waits, and the SDK releases it at once. The emulator gave most of those back at once, but held some for their whole lock, a minute, and delivered them again as delivery 2. A traced run showed it message by message: six messages released 42 ms after a batch of 14 came back as delivery 2 exactly 60 s later. The same run with the prefetch released nothing and had no such delivery (39 before, 0 after).
- **The cost.**
  - Up to 20 messages per subscription sit locked in a replica's cache until the next receive takes them. Each service runs one replica today, so no other replica waits for them.
  - A stopping listener releases its cache when it closes its link.
- **Not changed.** A receive cancelled mid-batch (a host stop or a listener pause) still leaves the messages it took locked for a lock period on any broker. How long that may be is decided on #598, in the amendment below.

## Amendment (#598): a message in flight at a stop may wait one lock period

- **Owner decision (2026-12-04, on #598): accepted as it is.** A message a service host had already received when it stopped or paused may reach it up to one lock period late. The lock period is Service Bus's default of 60 s, since `MessagingTopology` (`src/AppHost/Wiring/Messaging.cs`) sets no `LockDuration`. Nothing is shortened.
- **When it happens.**
  - Wolverine cancels a listener's receive when its host stops (a deploy, a restart, a scale-in) or when the listener pauses (back pressure above 1000 queued envelopes, an inbox outage).
  - A receive cancelled while it is collecting a batch drops the messages it has already been given without settling them (Azure.Messaging.ServiceBus 7.20.1 with Microsoft.Azure.Amqp 2.7.0, `ReceiveAsyncResult`). The broker keeps them locked until the lock lapses and then delivers them again.
  - This happens on any broker, a Standard namespace as on the emulator.
- **What it costs.** Only those few messages are late, by at most a minute, about once per deploy or restart. Each service runs one replica, and events between services are asynchronous, so no caller waits on them. Nothing is lost: the redelivery goes through the durable inbox like any other and counts as one of the subscription's deliveries.
- **The alternative, not taken.** A 30 s `LockDuration` would halve the delay. But any message whose inbox write, or whose wait in the listener's prefetch cache (#596), took longer than the lock would then be delivered again. The inbox discards such a delivery as a duplicate, yet it uses one of the message's deliveries, and the extra work comes at the busiest moments.
- **For tests.** `Broker.DeliveryTimeout` (90 s) already covers one lock period plus the redelivery.

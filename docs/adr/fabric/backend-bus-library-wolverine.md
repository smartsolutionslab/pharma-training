# Messaging library: Wolverine

**Status:** Accepted (generated)

## Decision

Wolverine (MIT) carries integration events. Each module's unit of work is Wolverine's EF Core outbox over the module's DbContext: queued events are stored in the same transaction as the module's changes and sent after commit; incoming messages go through a durable inbox. Envelopes are kept in the `wolverine` schema of the project's database.

An integration event that one module publishes and another module of the same host consumes does not cross the broker: Wolverine routes a message it has a consumer for to a durable local queue in the host (`local://<namespace>.contracts.<module>.<event>/` in the host log, in lower case), and consults the broker's routing only for a message no module of the host consumes. The host's local queues are durable (`UseDurableLocalQueues()` in `src/Host/Wiring/Messaging.cs`): such an event is stored with the publishing module's changes, in the same transaction, and stays in the inbox (`wolverine.wolverine_incoming_envelopes`) until its consumer succeeds, so a host that stops meanwhile delivers it after a restart. It is retried and dead-lettered as below, exactly as one from the broker. The broker carries only what another service sends or receives: the host publishes an event none of its modules consume to a queue, created at startup through the management API, named after its full type name, and listens to the queue of each event its modules consume, where another service's events arrive. This is intended: modules of one host are not worth a broker hop per event, and the outbox and inbox keep the local queue durable. With `backend.topology: services` every event goes to a topic named after its full type name instead of a queue, and each service host subscribes to the topic of each event it consumes with a subscription of its own, named after its module, which the AppHost passes it as `Messaging:Subscription` (a service host started without it fails at startup): services listening on one queue named after the event would compete for it, and an event would reach only one of the services that consume it.

Wolverine discovers only consumers (`*Consumer`) in the modules' Application projects. Commands and queries stay with the project's own mediator; Wolverine is not used as a second one.

A consumer that throws is retried with backoff before its message is given up, as the in-process outbox does: the retries come 1, 2, 4, 8, 16 and 32 seconds after the failure before them, seven attempts within about a minute. Each retry is scheduled in the durable inbox rather than waited for in memory, so it survives a restart and the listener goes on delivering other messages. A message whose seventh attempt fails moves to `wolverine.wolverine_dead_letters` with its exception; setting `replayable = true` on its row delivers it again. That holds for a message the host received from the broker too: Wolverine's Azure Service Bus transport would move it to a dead-letter queue on the broker (`wolverine-dead-letter-queue`) instead, which the host turns off, so a developer looks in one place. A minute rides out a database restart, a failover or a broker reconnect; a failure that outlasts it is no longer transient and belongs in front of a developer. The outbox, which keeps a failed message in the module's own table, tries ten times over about eight and a half minutes; Wolverine stops sooner because its dead letters are the place a developer looks, and replays from.

Wolverine generates handler code at startup (`WolverineFx.RuntimeCompilation`). Production deployments should pre-generate it with `dotnet run --project src/Host -- codegen write` and static type loading; wiring that into the release build is open.

## Consequences

- No event is lost when the broker is down: it waits in the outbox. Events between modules of the host do not wait: they never reach the broker.
- An event a module of the host consumes is not sent to the broker at all, so another service never receives it. Letting a service consume it too, or moving a module to a host of its own, changes the routing in `src/Host/Wiring/Messaging.cs`.
- Delivery is at least once, and a failed consumer runs again: consumers must be idempotent.
- A consumer that fails for good is dead-lettered after about a minute, not at once.

## In this project

Written by hand from fabric 0.10.0's azure-service-bus pack; `fabric.yaml` still records `rabbitmq` (docs/adr/0053). This project departs from the generated text in two ways: every topic and subscription is declared by the AppHost from `MessagingTopology`, not created by the messaging library at startup, and no service is given a management address, the emulator's included; published, each service reaches the namespace under its own managed identity, with roles per topic and subscription.

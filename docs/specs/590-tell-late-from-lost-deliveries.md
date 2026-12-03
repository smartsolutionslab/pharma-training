# #590: Tell a late delivery from a lost one

Spec, plan and tasks for issue #590 (architect, phases 1 to 3). Production code changes in one place only, a decorator
around the Service Bus mapping every service host already uses (`src/Host/Messaging`). It logs at `Debug`, which no
committed setting turns on. Everything else is test code in `tests/Integration.Tests` and `tests/Host.Tests`.

ADRs and guide sections this relies on:

- **0053** (deployed messaging runs on Azure Service Bus, with its amendment as built):
  - every subscription listener has the durable inbox, so a message is stored in the service's
    `wolverine.wolverine_incoming_envelopes` and completed on Service Bus before any consumer runs. The inbox wait
    therefore sees `nothing` exactly when the listener never stored the envelope;
  - the one path to a subscription's native `$DeadLetterQueue` is an envelope the inbox could not store. It is requeued,
    redelivered after its lock lapses (one minute by default), and dead-lettered natively after 10 deliveries in run mode.
    A Service Bus delivery count above 1 in the receive log and a non-zero dead-letter count are the two facts that show it;
  - the topic is the event's full name in lower case. The subscription is the module's name (`Messaging.Topic`,
    `Messaging.Subscription`, `MessagingTopology.Of(module).Consumed` in `src/AppHost/Wiring`);
  - the tests may use the emulator's management endpoint (`emulatorhealth`) and their own client (`Broker.ConnectAsync`).
    No service is given either.
- **AGENTS.md, Topology: services and Messaging library: Wolverine**: host-wide code lives in `src/Host` and its
  `Wiring/`. A service host's `Program.cs` stays as generated.
- **fabric**: `backend-bus-transport-azure-service-bus`, `backend-bus-library-wolverine`,
  `backend-test-integration-aspire-fixture` (one application per run, `AspireFixture`), `backend-test-framework-xunit`,
  `backend-test-assertions-shouldly`, `backend-test-mocks-nsubstitute`, `test-discipline-red-first`.

## 1. What is true today (verified at 3d809e20)

- Six identical loops poll `select status from wolverine.wolverine_incoming_envelopes where id = @id` every 250 ms for
  up to `Broker.DeliveryTimeout` (90 s), then throw
  `TimeoutException("<Module>'s inbox held envelope <id> as <status|nothing>, not Handled, after 90 s.")`. They are
  `AssessmentDatabase`, `CatalogDatabase`, `CertificationDatabase`, `ComplianceDatabase` and `LearningDatabase`
  `.WaitUntilHandledAsync(aspire, messageId, ct)`, plus a private copy in `CatalogCourseVersionsTests`. They are called
  from 27 places. None of them knows the event's type, so none knows the topic.
- **Wolverine logs no receipt from Service Bus at the moment it takes a message.** Checked in WolverineFx 6.67.0 by
  decompiling `Wolverine.dll` and `Wolverine.AzureServiceBus.dll`:
  - The only "Received" log is `WolverineRuntime.Received` (`LoggerMessage`, `LogLevel.Debug`, event id 101,
    `"{CorrelationId}: Received {Name}#{Id} at {Destination} from {ReplyUri}"`, category
    `Wolverine.Runtime.WolverineRuntime`). `HandlerPipeline.recordReceivedOnce` calls it when the envelope is
    deserialised for handling. With the durable inbox, that is after the envelope has been stored. An envelope the
    listener received but could not store would never be logged, so raising that category is no answer.
  - `BatchedAzureServiceBusListener.listenForMessages` receives a batch, calls the mapper's `MapIncomingToEnvelope` for
    each message, then hands the batch to the durable receiver. It logs only errors: `Error while reading message`,
    `Error while trying to retrieve messages`, and a Warning for an entity that does not exist. Every listener kind
    (inline, session, batched, dead-letter recovery) calls the mapper first.
- `src/Host/Wiring/Messaging.cs` installs the project's mapper on every subscription listener:
  `.UseInterop((runtime, endpoint) => new IncomingEnvelopeGuard(new AzureServiceBusEnvelopeMapper(endpoint, runtime)))`.
  `runtime` is `IWolverineRuntime`, which has `LoggerFactory` and `Services`. `endpoint.Uri` is
  `asb://topic/<topic>/<subscription>`. So the mapper is the one hook every received message passes through, before the
  inbox.
- A service host's console output reaches the test run in two ways:
  - `ResourceLoggerService` holds it per resource (`OrganisationInvitationMailRaceTests.ServiceLog` watches it).
  - Aspire 17's `ResourceLoggerForwarderService` (decompiled) forwards every line to the test host's `ILogger` under
    `<AppHost>.Resources.<service>`, at `Information`, or `Error` for stderr. That is the run's log the fixture's own
    lines reach.
  - No `ClearProviders` in `src/ServiceDefaults`: the hosts keep the default console provider, which honours
    `Logging:LogLevel:<category>`.
- `Broker` already holds one shared `ServiceBusClient` and a `ServiceBusAdministrationClient` against the emulator's
  `emulatorhealth` endpoint. The tests use `TopicExistsAsync` and `CreateSubscriptionAsync` on it today.

## 2. Decision in one paragraph

Each service host wraps its Service Bus mapping in a `ReceivedEnvelopeLog`. It logs every message the listener takes at
`Debug` with the envelope id, the message type, the listener's address (topic and subscription), Service Bus's message
id, its enqueued time, its delivery count and the time it was taken. Only the integration tests' fixture turns that
category up to `Debug`, on every service host, through `Logging__LogLevel__…`, so no other run logs it. The fixture
watches every service's resource log from before the start. It keeps each service's last line with the time it saw
it, and indexes every receipt line by envelope id. One shared `InboxWait` replaces the six loops. When it times out,
it appends three facts to the existing first sentence:

1. whether and when the service received the envelope, from that index;
2. for every subscription of the module, from `MessagingTopology`, the active and dead-letter message counts. These are
   read by **peeking** the subscription and its `$DeadLetterQueue`, which consumes nothing, locks nothing and also says
   where the awaited message id sits;
3. the service's last log line and its time.

Finding a cause is not in this issue's first change. Section 6 says what follows once the facts show one.

## 3. The receive log (host)

### 3.1 `ReceivedEnvelopeLog`

New file `src/Host/Messaging/ReceivedEnvelopeLog.cs`, namespace `SmartSolutionsLab.PharmaTraining.Host.Messaging`:

```csharp
public sealed partial class ReceivedEnvelopeLog(IAzureServiceBusEnvelopeMapper inner, Uri listener, ILogger<ReceivedEnvelopeLog> logger, TimeProvider time)
    : IAzureServiceBusEnvelopeMapper
```

- `MapEnvelopeToOutgoing` delegates to `inner` unchanged.
- `MapIncomingToEnvelope(envelope, incoming)` guards both arguments with `Ensure.That`, calls `inner` first, then
  logs. `IncomingEnvelopeGuard` never throws, so nothing is skipped. It logs after mapping so that `envelope.Id` is the
  id the inbox stores, and `envelope.MessageType` is what Wolverine dispatches by, `pharma-training.refused-broker-message`
  for a refused message.
- One `[LoggerMessage]`, `Level = LogLevel.Debug`, `EventId = 590`. The message text is fixed, because the fixture
  parses it:

  ```text
  Service Bus delivered envelope {EnvelopeId} ({MessageType}) at {ReceivedAt:O} through {Listener}: message {MessageId}, enqueued {EnqueuedAt:O}, delivery {DeliveryCount}
  ```

  - `ReceivedAt` is `time.GetUtcNow()`.
  - `Listener` is the endpoint's `Uri` (`asb://topic/<topic>/<subscription>`).
  - `MessageId`, `EnqueuedTime` and `DeliveryCount` come from `ServiceBusReceivedMessage`.
- A public constant `ReceivedEnvelopeLog.Prefix = "Service Bus delivered envelope "` names the parsed prefix in the
  host. The fixture repeats the literal, since Integration.Tests does not compile `src/Host`. Task 2's test fails if
  the two drift.
- At `Information`, the default of every committed `appsettings*.json`, `IsEnabled(Debug)` is false and the
  source-generated method returns at once. Nothing is logged in staging or production, and nothing needs a new setting.

### 3.2 Wiring

In `src/Host/Wiring/Messaging.cs`, the `UseInterop` factory becomes:

```csharp
.UseInterop((runtime, endpoint) => new ReceivedEnvelopeLog(
    new IncomingEnvelopeGuard(new Wolverine.AzureServiceBus.Internal.AzureServiceBusEnvelopeMapper(endpoint, runtime)),
    endpoint.Uri,
    runtime.LoggerFactory.CreateLogger<ReceivedEnvelopeLog>(),
    runtime.Services.GetRequiredService<TimeProvider>()))
```

`AddServiceDefaults()` registers `TimeProvider.System`. A comment says why: it is the one point every message from
Service Bus passes before the inbox (#590).

### 3.3 Switched on in the integration tests only

In `AspireFixture.InitializeAsync`, the loop over `Services` that already sets the mini-dump variables also sets:

```text
Logging__LogLevel__SmartSolutionsLab.PharmaTraining.Host.Messaging.ReceivedEnvelopeLog = Debug
```

The fixture names it as a constant, `ReceiveLogCategory`. A comment cites #590. `Program.cs`, the AppHost and every
`appsettings*.json` stay as they are.

## 4. What the fixture keeps of each service's log

New file `tests/Integration.Tests/ServiceLogs.cs`, `public sealed class ServiceLogs : IAsyncDisposable`, owned by the
fixture and exposed as `AspireFixture.ServiceLogs`.

- `static ServiceLogs Watch(DistributedApplication app, IReadOnlyList<string> services, CancellationToken stop)`. It is
  called right after `BuildAsync` and before `StartAsync`, beside `WatchServicesAsync`. It starts one task per service
  over `ResourceLoggerService.WatchAsync(resource)`, where `resource` is the model's resource of that name, as
  `ServiceLog.WatchAsync` finds it.
- For each line of each batch, with `seen = TimeProvider.System.GetUtcNow()` taken once per batch:
  - `last[service] = new LastLine(line.Content, seen)`;
  - if the content contains `"Service Bus delivered envelope "`, the GUID that follows is parsed. On success,
    `receipts.AddOrUpdate((service, id), new Receipt(seen, line.Content, 1), …count + 1)`. A redelivery then shows as a
    count above 1, besides the delivery number in the line.
- Answers, all thread-safe (`ConcurrentDictionary`), never blocking:
  - `Receipt? ReceiptOf(string service, Guid envelopeId)`;
  - `LastLine? LastLineOf(string service)`.

  `Receipt(DateTimeOffset SeenAt, string Line, int Times)` and `LastLine(string Content, DateTimeOffset SeenAt)` are
  records, one file each.
- Disposed in `AspireFixture.DisposeAsync` before the app, with the other watchers' cancellation (`stopWatching`).
- Memory: one entry per received envelope per service, a few thousand per run. Lines are kept only as the last one and
  the receipts.

## 5. The inbox wait and its diagnosis

### 5.1 One wait

New file `tests/Integration.Tests/InboxWait.cs`, `internal static class InboxWait`:

- `Task WaitUntilHandledAsync(AspireFixture aspire, string service, Guid messageId, CancellationToken ct)` waits for
  `Broker.DeliveryTimeout`.
- `Task WaitUntilHandledAsync(AspireFixture aspire, string service, Guid messageId, TimeSpan timeout, CancellationToken ct)`
  does the work.
- `service` is the resource name (`"learning"`). The module's display name in the message is the name with its first
  letter in upper case (`Learning`), so the first sentence stays exactly as it reads today.
- It opens the service's database through `WolverineStorageRows.OpenAsync(aspire, service, ct)` and runs the same
  250 ms loop and the same query. On timeout it throws:

  ```text
  TimeoutException($"{Module}'s inbox held envelope {id} as {status ?? "nothing"}, not Handled, after {timeout.TotalSeconds} s. {await DeliveryDiagnosis.DescribeAsync(aspire, service, id, ct)}")
  ```

- The five `<Module>Database.WaitUntilHandledAsync` keep their signatures and become one line each, delegating to
  `InboxWait`. The private copy in `CatalogCourseVersionsTests` calls `CatalogDatabase.WaitUntilHandledAsync`. The 27
  call sites do not change.

### 5.2 The diagnosis

New file `tests/Integration.Tests/DeliveryDiagnosis.cs`, `internal static class DeliveryDiagnosis`,
`Task<string> DescribeAsync(AspireFixture aspire, string service, Guid messageId, CancellationToken ct)`. It runs three
parts. Each is bounded by 15 s of its own and wrapped so that a failure never hides the timeout: a part that throws
reads `"<part> could not be read: <ExceptionType>: <Message>"`. The parts are joined by a space, in this order and with
this text:

1. **Received.** From `aspire.ServiceLogs.ReceiptOf(service, id)`:
   - `"Received by {service}: never; its log has no \"Service Bus delivered envelope {id}\"."`, or
   - `"Received by {service}: at {SeenAt:O}, {Times} time(s); last: {Line}."`
2. **Subscriptions.** For every event in `MessagingTopology.Of(service).Consumed`, the topic `Messaging.Topic(event)`
   and the subscription `Messaging.Subscription(service)` (both `Aspire.Hosting`, `src/AppHost/Wiring/Messaging.cs`):
   - Through `Broker.ConnectAsync(aspire, ct)`'s shared `Client`, it creates one receiver on the subscription and one
     with `SubQueue = SubQueue.DeadLetter`, both `PrefetchCount = 0`.
   - It pages through `PeekMessagesAsync(250, fromSequenceNumber)` until a page is empty, or 5 000 messages are counted,
     which is then reported as `≥5000`.
   - For each message it counts it and checks whether `MessageId == id.ToString()`. A peek takes no lock and removes
     nothing. It also sees messages that Wolverine holds locked, which is the backlog the question is about.
   - The receivers are disposed.
   - The text is `"{service}'s subscriptions: {active} active, {deadLettered} dead-lettered in {n} topic(s)"`, then
     `" ({topic}: {a} active, {d} dead-lettered; …)"` for each topic with a count above 0, then
     `"; the envelope is active in {topic}"`, `"; the envelope is dead-lettered in {topic}"` or
     `"; the envelope is in none of them."`.
3. **Last line.** From `aspire.ServiceLogs.LastLineOf(service)`:
   - `"{service}'s last log line, at {SeenAt:O}: {Content}"`, or
   - `"{service} has logged nothing this run."`.

The three facts together tell the cases apart:

- **Late:** in the subscription, not received.
- **Taken and not stored:** received, inbox `nothing`, delivery count rising or dead-lettered natively.
- **Lost:** not in the subscription, never received.
- **Listener stopped:** the last line long before the timeout.

## 6. Out of scope, and what follows

- No change to the 90 s budget, to Wolverine's listener settings or to the subscriptions' lock and delivery count.
- If a CI failure's facts point at a cause, it is fixed in an issue of its own, opened from those facts and linked
  here. The causes might be a backlog, deliveries above 1, natively dead-lettered messages or a service that stopped
  logging. "Or here" in the issue applies only if the cause is found while this branch is still open.
- `RabbitMqOutboxCutover` and other waits (`WaitUntilHeldAsync`, `DeadLetteredAsync`) keep their messages. They wait for
  a consumer's effect or a dead letter, not for the inbox.

## 7. Plan

| Step | Where | Relies on |
|---|---|---|
| Receive log, unit-tested | `src/Host/Messaging/ReceivedEnvelopeLog.cs`, `tests/Host.Tests` | 0053 (mapper is the guard's seam), AGENTS Wolverine |
| Wiring and fixture switch, log index, receive test | `src/Host/Wiring/Messaging.cs`, `tests/Integration.Tests` | 0053, fabric aspire-fixture |
| One inbox wait with receipt and last line | `tests/Integration.Tests` | fabric xunit/shouldly, red-first |
| Subscription counts by peek | `tests/Integration.Tests` | 0053 (topic and subscription names, native DLQ path) |

Probe before task 4, in the first run that has Docker. A one-off test, not committed, peeks `learning`'s subscription to
`…editorial.courseversionretiredv1` and its `$DeadLetterQueue` through the shared client. Expected: both answer, the
dead-letter queue empty.

If the emulator refuses `PeekMessagesAsync`, use the management client instead:
`Broker.ConnectAsync(...).Administration.GetSubscriptionRuntimePropertiesAsync(topic, subscription)`, reading
`ActiveMessageCount` and `DeadLetterMessageCount`. The subscription part then says `"position unknown"` instead of where
the envelope is. If neither answers, escalate with `needs:decision` and the emulator's exact error.

No other step needs a probe. The decompiled Wolverine and Aspire code above settles the hook, the level and the
forwarding.

## 8. Tasks (one commit each, red first; scope `integration` unless noted)

### Task 1: `feat(host): log each envelope taken from Service Bus at Debug`

- Test first, in `tests/Host.Tests/ReceivedEnvelopeLogTests.cs`. Add `<PackageReference Include="Microsoft.Extensions.Diagnostics.Testing" />`
  to `tests/Host.Tests/Host.Tests.csproj`; the central version exists. Use a `FakeLogger<ReceivedEnvelopeLog>`, a
  `FakeTimeProvider`, a substitute inner mapper that sets `envelope.Id` and `MessageType`, and
  `ServiceBusModelFactory.ServiceBusReceivedMessage(messageId:, deliveryCount: 3, enqueuedTime:)`.
  - `A_taken_message_is_logged_at_debug_with_its_envelope_type_listener_and_delivery`: one record at `Debug`, whose
    message starts with `ReceivedEnvelopeLog.Prefix + id` and contains the type, `asb://topic/t/learning`, the message
    id, `delivery 3`, and the fake time in `O` format. The inner mapper was called once, before the record.
  - `Nothing_is_logged_where_debug_is_off`: with the fake logger's collector at a minimum of `Information`, no record,
    and the envelope is still mapped.
  - `An_outgoing_message_is_mapped_by_the_inner_mapper_alone`.
- Red: first add the class with `MapIncomingToEnvelope` delegating and no log. The first test then fails with
  `logger.Collector.Count should be 1 but was 0`.
- Then add the `[LoggerMessage]`.

### Task 2: `feat(integration): every service host logs its receipts in the test run`

- Add `ServiceLogs`, `Receipt` and `LastLine` (section 4), and `AspireFixture.ServiceLogs`, started and disposed as
  described.
- Test first: `tests/Integration.Tests/ReceiveLogTests.cs`:
  - `A_published_events_envelope_shows_up_in_the_receiving_hosts_log`:
    - make `published = LearningDatabase.Published(Guid.CreateVersion7())` and a fresh `messageId`;
    - send `Retired(published)` with `Broker.SendAsync(aspire, LearningDatabase.RetiredType, …, messageId, ct)`. A
      retirement before its version is kept (`LearningCourseVersionRetirementsTests`), so it is harmless;
    - wait with `LearningDatabase.WaitUntilHandledAsync`;
    - assert that `aspire.ServiceLogs.ReceiptOf("learning", messageId)` is not null, with the custom message
      `"learning's log never mentioned envelope {messageId} as delivered from Service Bus."`, and that its `Line`
      contains `asb://topic/smartsolutionslab.pharmatraining.contracts.editorial.courseversionretiredv1/learning`.
  - Extend `AspireFixtureServicesTests` with
    `Every_service_host_logs_what_it_takes_from_service_bus_in_the_test_run`, in the shape of the mini-dump test: every
    service's environment has `Logging__LogLevel__SmartSolutionsLab.PharmaTraining.Host.Messaging.ReceivedEnvelopeLog`
    = `Debug`.
- Red, run against the code without the wiring and without the fixture's variable. Run only these two tests:
  `dotnet test --project tests/Integration.Tests/Integration.Tests.csproj -- --filter-method "*envelope_shows_up_in_the_receiving_hosts_log" --filter-method "*logs_what_it_takes_from_service_bus*"`
  (xunit v3 ORs filters of one kind).
  Expected:
  - `aspire.ServiceLogs.ReceiptOf("learning", …) should not be null but was null. learning's log never mentioned envelope … as delivered from Service Bus.`
  - `context.EnvironmentVariables should contain key "Logging__LogLevel__…ReceivedEnvelopeLog" … but does not`.
- Then wire it (section 3.2) and set the variable (section 3.3). Both tests pass. A grep of the run's log for the id
  finds the forwarded `learning` line.
- Add `5 ReceiveLogTests` to `shard-weights.txt`, or leave it out: a missing class weighs 5.

### Task 3: `test(integration): an inbox wait that times out says whether the envelope was received`

- Add `InboxWait` and `DeliveryDiagnosis` with parts 1 and 3 only (section 5). Make the five
  `<Module>Database.WaitUntilHandledAsync` and the `CatalogCourseVersionsTests` copy delegate to it.
- Before that move, run the covering tests and quote them passing, under `## Tests observed passing before the change`:
  `EditorialRepublishTests`, `LearningCourseVersionRetirementsTests` and `CatalogCourseVersionsTests`. They must pass
  unchanged after it.
- Test first: `tests/Integration.Tests/InboxWaitTests.cs`:
  - `A_wait_for_an_envelope_never_sent_fails_saying_it_was_never_received_and_naming_the_last_log_line`;
  - `InboxWait.WaitUntilHandledAsync(aspire, "learning", Guid.CreateVersion7(), TimeSpan.FromSeconds(3), ct)`;
  - `Should.ThrowAsync<TimeoutException>`, then the message contains `"Learning's inbox held envelope"`,
    `"as nothing, not Handled, after 3 s."`, `"Received by learning: never"` and `"learning's last log line, at "`.
- Red: with `DescribeAsync` answering `string.Empty`, the test fails with
  `… should contain "Received by learning: never" but was "Learning's inbox held envelope … as nothing, not Handled, after 3 s. "`.

### Task 4: `test(integration): an inbox wait that times out counts its subscriptions`

- Run the probe in section 7 first.
- Test first: extend `InboxWaitTests` with
  `A_wait_for_an_envelope_never_sent_counts_the_modules_subscriptions_and_finds_it_in_none`. The message contains
  `"learning's subscriptions: "`, `" dead-lettered in "` and `"the envelope is in none of them."`.
- Red: before part 2 exists, the test fails with `… should contain "learning's subscriptions: " but was …`.
- Then add part 2 (section 5.2).
- Optionally, a second test exercises the "active in" path. It creates a subscription of its own with
  `Broker.BindQueueAsync`, sends to it, and calls the peek helper directly (`DeliveryDiagnosis.PeekAsync(client, topic,
  subscription, id, ct)`, internal). It must not send to a service's real subscription, which the service would consume.

### Not a task

PR text: `## How it was verified` quotes a grep of a shard's log for one envelope id, showing the forwarded receive
line, and one forced timeout message from `InboxWaitTests`.

# #596: Deliveries that arrive only after their lock lapses

Spec, plan and tasks for issue #596 (architect, phases 1 to 3). This issue is an investigation first. The spec says what
the code shows, ranks the causes it leaves open, and gives the experiments and run instrumentation that tell them apart.
It then gives the fix for each cause. Everything the investigation adds is test code, or test-run configuration that is
off unless a variable asks for it. No committed setting raises a host's logging. The one production change (Task 5) is
made only if the experiments name the cause it removes.

ADRs and guide sections this relies on:

- **0053** (deployed messaging runs on Azure Service Bus, with its amendment as built):
  - every subscription listener has the durable inbox. A message is stored in the inbox and completed on Service Bus
    before any consumer runs;
  - the emulator (2.0.1, pinned by digest) is for development and the tests only. The subscriptions keep the default
    one-minute lock, and a subscription is delivered up to 20 times, or 10 on the emulator (`MaxDeliveryCount` in
    `src/AppHost/Wiring/Messaging.cs`);
  - the tests may use the emulator's management endpoint and a client of their own (`Broker`). No service is given
    either.
- **AGENTS.md, Topology: services and Messaging library: Wolverine**: host-wide code lives in `src/Host` and its
  `Wiring/`, and a service host's `Program.cs` stays as generated. A consumer that throws is retried, never swallowed.
- **AGENTS.md, Message transport: Azure Service Bus**: no queues of our own (the emulator's 50-entity limit), and no
  management rights for a service.
- **#590's spec** (`docs/specs/590-tell-late-from-lost-deliveries.md`): the receive log (`ReceivedEnvelopeLog`) at
  `Debug`, raised by the fixture alone, and the inbox wait's diagnosis.
- **fabric**: `backend-bus-transport-azure-service-bus`, `backend-bus-library-wolverine`,
  `backend-test-integration-aspire-fixture`, `backend-test-framework-xunit`, `backend-test-assertions-shouldly`,
  `test-discipline-red-first`.

## 1. What was measured (the developer's runs, before this spec)

All runs used one app, the Service Bus emulator from Aspire and WolverineFx 6.67.0. Routing is
`UseTopicAndSubscriptionConventionalRouting`, with the durable inbox on all listeners. Wolverine's defaults apply: the
batched listener, prefetch 0, `MaximumMessagesToReceive` 20 and `MaximumWaitTime` 5 s.

- #594's shard 3 had 154 envelopes logged only as `delivery 2`, 60.1 to 66.7 s after Service Bus enqueued them. None of
  them had a `delivery 1` line. All came during a heavy burst, while thousands of first deliveries were late. With a
  30 s `MaximumWaitTime` the count was 97.
- `DemoSeederTests` plus `EditorialRepublishTests`: 79 on main before #595 (21860b49), and 0 after it.
- The full shard 3 after #595 had 16. They came at two moments, 14:10:56 and 14:11:10, right after a short burst, on
  these subscriptions:
  - `editorial.courseversionpublishedv3/{certification,compliance,learning}`;
  - `editorial.testdefinitionpublishedv2/assessment`.
- Shards 1 and 2 had 0. No service host stopped in those windows; the fixture logs every stop.

So Service Bus counted a first delivery that never reached the listener's mapping. The message stayed locked until its
one-minute lock lapsed, and came again. This correlates with bursts on the emulator.

## 2. What the code shows (verified at e0af8e5d)

The packages were decompiled with ilspycmd 11.2 from the NuGet cache:
- `Wolverine.AzureServiceBus.dll` and `Wolverine.dll`, both 6.67.0, `lib/net10.0`;
- `Azure.Messaging.ServiceBus.dll` 7.20.1, `lib/net8.0`;
- `Microsoft.Azure.Amqp.dll` 2.7.0, `lib/net8.0`, the version Azure.Messaging.ServiceBus 7.20.1's nuspec depends on.

Line numbers are those of the decompiled source, and serve as a guide only. The method names are the reference.

### 2.1 Which listener runs, and how it is built

- **Our wiring.** `src/Host/Wiring/Messaging.cs:58` turns on the durable inbox for every listener. Lines 106–115 wrap
  every subscription listener's mapper in `ReceivedEnvelopeLog(IncomingEnvelopeGuard(AzureServiceBusEnvelopeMapper))`.
  Nothing sets a prefetch count, a receive size, a wait time or a listener mode.
- **The listener.** For a subscription without sessions whose mode is not Inline,
  `AzureServiceBusTransport.buildListenerForSubscription` builds a `BatchedAzureServiceBusListener` (decompiled line
  787). Its `ServiceBusReceiver` is created with `BuildReceiverOptions(subscription)`, which is just
  `new ServiceBusReceiverOptions { PrefetchCount = endpoint.PrefetchCount }` (line 810).
- **The defaults.** `AzureServiceBusEndpoint.PrefetchCount` is 0 unless the endpoint or the transport sets it. Only a
  `NativeAck` endpoint gets a non-zero default. `MaximumMessagesToReceive` is 20 and `MaximumWaitTime` 5 s
  (`AzureServiceBusEndpoint`, lines 29, 37 and 73–102). The defaults are therefore what §1 assumed.
- **The setting exists.** A transport-wide prefetch is `AzureServiceBusConfiguration.PrefetchCount(int)` (line 58), and
  a listener's own is `AzureServiceBusSubscriptionListenerConfiguration.PrefetchCount(int)` (line 211).

### 2.2 What `BatchedAzureServiceBusListener` does with what it receives

`listenForMessages` (lines 289–367) loops while its token is not cancelled:

1. `await _receiver.ReceiveMessagesAsync(20, 5 s, token)`.
2. If the list is empty, it waits `IdleDelays.For(endpoint)`, 250 ms by default (`IdleDelays.Default`), and loops.
3. Otherwise, for **every** message it builds an `AzureServiceBusEnvelope` and calls `_mapper.MapIncomingToEnvelope`.
   The token is not checked inside this loop. A message whose mapping throws is dead-lettered natively and logged at
   Error (`Error while reading message {Id} from {Uri}`).
4. It awaits `_wolverineReceiver.ReceivedAsync(this, envelopes)`. For a durable listener this is
   `DurableReceiver.ProcessReceivedMessagesAsync`, which **awaits the inbox write** (`_inbox.StoreIncomingAsync`) before
   it returns. Only then does the loop call `ReceiveMessagesAsync` again.
5. An exception from steps 1–4 is logged:
   - at Error: `Error while trying to retrieve messages from Azure Service Bus {Uri}`;
   - or, for a missing entity, at Warning;
   - then the loop backs off (100 ms × failures, at most 1 s) and receives again. The listener is not restarted.

So **once `ReceiveMessagesAsync` has returned a message, Wolverine maps it, and the receive log logs it.** Nothing in
the listener drops a returned batch: not an error, not back pressure, not a full buffer. Everything after the mapper
leaves a `delivery 1` line behind:
- the inbox write, a duplicate, or a latched receiver that defers the envelope back to Service Bus;
- the Information line `Discarding a duplicate delivery of envelope {EnvelopeId}` (`DurableReceiver`, line 1468).

A first delivery that has no `delivery 1` line was therefore lost **inside `ServiceBusReceiver.ReceiveMessagesAsync`,
or before it**.

### 2.3 Back pressure, pauses and stops

- **Back pressure.** `BackPressureAgent.CheckNowAsync` runs every 2 s (`BackPressureSweeper.Interval`). When the local
  queue count exceeds `BufferingLimits.Maximum`, 1000 by default (`Endpoint`, line 109: `new BufferingLimits(1000,
  500)`), it calls `ListeningAgent.MarkAsTooBusyAndStopReceivingAsync`. That method:
  - calls `Listener.StopAsync()` and then `DisposeAsync()`;
  - logs at Information: `Marked listener at {Uri} as too busy and stopped receiving…` (line 730).
- **A stop.** `BatchedAzureServiceBusListener.StopAsync` (lines 145–152):
  - cancels the loop's token and awaits the loop;
  - then calls `_receiver.CloseAsync()`. That drains the link if it has credit, and closes it.
- **Other pauses.** These all stop the listener the same way, and each logs at Information or Warning:
  - `PauseAsync`: `Pausing message listening at {Uri}`;
  - `PauseForInboxRecoveryAsync`: `Paused listener at {Uri} — inbox database unavailable`;
  - `StopAndDrainAsync`: `Stopped message listener at {Uri}`;
  - `RestartAsync`, for a faulted receiver: Critical, `…has terminally faulted; forcing a full listener rebuild`.
- **These lines are already in a run's log.** The service hosts log `Default` at Information
  (`src/Services/*/Host/appsettings.json`), and Aspire forwards every line of a host to the test run's log (#590's spec,
  §1). A listener stop in the windows of §1 would therefore already show up there.

### 2.4 What the SDK does with a delivery when no receive call is waiting (prefetch 0)

- **Credit is issued on demand, and stays out.** With `PrefetchCount` 0 the receive link is opened with
  `TotalLinkCredit = 0` and `AutoSendFlow = false`. In `AmqpConnectionScope.CreateReceivingLinkAsync` (line 421),
  `SettleType` is `SettleOnDispose` for PeekLock (line 422).
  - `ReceivingAmqpLink.BeginReceiveMessages` (Microsoft.Azure.Amqp) issues credit for the call's 20 messages when it
    registers a waiter (`GetOnDemandReceiveCredit`, around line 716).
  - `AmqpReceiver.ReceiveMessagesAsyncInternal` (Azure.Messaging.ServiceBus, lines 280–335) drains the link only for a
    **session** receiver.
  - So for our receivers, credit stays out between calls:
    - all 20 after a receive that timed out empty;
    - 20 − n after a batch of n < 20 that ended on its 20 ms batch timer (`ReceiveAsyncResult.Add`/`OnTimer`).
- **A delivery that arrives with no waiter is released.** `ReceivingAmqpLink.OnReceiveMessage` (lines 994–1047) checks
  whether a receive is waiting:
  - if one is, the message goes to it;
  - if none is, and `!AutoSendFlow && SettleType != SettleOnSend` (line 1022, our case), it calls
    `ReleaseMessage(message)` (line 1034). That is a settled disposition with the AMQP `Released` outcome.
  - with prefetch above 0 (`AutoSendFlow` true), the same message is queued in the link's cache instead (line 1028), and
    the next receive call returns it.
  - Either way, nothing in the SDK reports it to the caller. The release is traced only:
    - Microsoft-Azure-Amqp event 17, `received message (id=<delivery id>,…)`, at Verbose;
    - then event 6, `update delivery <id> (settled=True,state=Released…)`, at Verbose, from
      `OnDisposeDeliveryInternal` → `AmqpTrace.AmqpDispose`.
- **The windows with no waiter, in our listener.** Each has credit out:
  - (a) the 250 ms idle delay after an empty 5 s receive;
  - (b) from the moment a batch returns until the next `ReceiveMessagesAsync`: the mapping plus **the inbox write**,
    which is slow during a burst;
  - (c) any time a transfer the broker sent for an earlier call arrives after that call ended (its 5 s wait, or its
    20 ms batch window).
- **A receive cancelled mid-batch discards what it held.** The cancellation callback in
  `ReceiveAsyncResult.Initialize` (line 95) signals `TaskCanceledException`. Any messages already added to that result
  (in its 20 ms batch window) are never returned, released or settled. They stay locked until the lock lapses, **on any
  broker**. This happens only when the listener's token is cancelled, as in a stop, back pressure or a pause (§2.3).
- **What the SDK traces.** `ServiceBusReceiver.ReceiveMessagesAsync` raises Azure-Messaging-ServiceBus events:
  - 7, `ReceiveBatchAsync start`;
  - 8, `ReceiveBatchAsync done. Received 'n' messages. LockTokens = …`;
  - 9, the receive's exception;
  - 115, a cancelled receive;
  - 38, `Receive Link Closed`, and 37, `Link state lost`.
- **Not verified**, because it is the broker's side and cannot be read from the code:
  - what the emulator does with a `Released` disposition: make the message available again at once, or hold it until
    the lock lapses;
  - whether it counts a delivery;
  - what a real Standard namespace does with one.

  The experiments in §4 answer the emulator's part.

### 2.5 What else is ruled out from the code and the measurements

- **A lost log line, not a lost delivery.** In that case the first delivery would have been stored and completed. The
  inbox wait would have ended at once, and delivery 2 would have been logged by `DurableReceiver` as
  `Discarding a duplicate delivery…`. The developer's runs show waits of 60 s or more. Task 1 checks for the duplicate
  line.
- **An exception in the mapping.** `IncomingEnvelopeGuard` catches every exception from Wolverine's mapper.
  `ReceivedEnvelopeLog` maps first and logs after. A throw past both would be logged at Error and dead-lettered
  natively, not delivered a minute later.

## 3. Hypotheses, ranked

**Amended after Task 2 (`6e5d21ea`) and Task 1.**
- **H1 is refuted on the emulator (2.0.1).** A delivery released by its receiver comes back at once, as delivery 1 (E1a, after 0.0–1.1 s). A message sent while no receive call waits is returned by the next receive as delivery 1 (E1b). A release never costs a lock period there and never raises the delivery count.
- **H2 is ruled out for the measured runs (Task 1).** None of the four kept logs (#594's shard 3 twice, the pair before #595, shard 3 after #595) has a listener marked too busy, paused, stopped or restarted, a receive error, or a discarded duplicate.
- **What remains:** all 346 late deliveries in them are delivery 2 after 55 s or more, none had a delivery 1, and none came back early. A late delivery was therefore transferred and then neither settled nor released (H3), or counted without being transferred (H4).
- **H3 is the remaining SDK-side candidate**, but it weighs less than §3.2 says. A detach that the SDK does not retry within `ReceiveMessagesAsync` would leave Wolverine's `Error while trying to retrieve messages`, and there is none.
- **Task 4's trace decides between H3 and H4.** Task 5 and Task 6 (the prefetch) are dropped, since they rest on H1.
- **After Task 4:** the trace showed H1 after all, in a variant E1b missed (§5.1). There was no detach during the run (H3), and every late delivery had a release on its link 60 s before it. Tasks 5 and 6 are back.

The original ranking follows, as written before the experiments.

1. **H1: a delivery released because no receive call was waiting for it** (§2.4). The broker transfers a message onto
   credit our receiver left outstanding, while no `ReceiveMessagesAsync` call is waiting. Microsoft.Azure.Amqp releases
   it. The emulator holds the released message until its lock lapses and counts the delivery, so the message comes
   back after 60 s as delivery 2. This fits every measurement:
   - the delivery count is 2 and there is no mapping;
   - the delay is 60 s plus the time to the next receive;
   - it follows bursts: window (b) grows with the inbox write's time, and a lagging emulator makes window (c) likely;
   - a 30 s wait lowers the count: fewer empty receives means fewer windows (a) and (c).

   One fact weighs on window (a) alone. Shards 1 and 2 had no late delivery, although a 250 ms window after every empty
   5 s receive would catch some idle traffic. So either the emulator does not send onto idle credit, or it releases
   such messages at once. Then they show up as an early `delivery 2`, which the developer's count of late ones would
   miss. E1b and Task 1 settle this.
2. **H3: the receive link or connection was detached under load with transfers in flight.** A delivery on a link that
   closes is never returned. Whether the emulator then holds it for the lock is its own behaviour. It would show as:
   - SDK events 37 and 38, or Microsoft-Azure-Amqp event 9 (`detach link`);
   - Wolverine's Error `Error while trying to retrieve messages…`, which is already in the run's log, because the SDK
     retries transient errors inside `ReceiveMessagesAsync` only up to its retry policy.
3. **H2: a listener stopped or paused with a receive in flight** (§2.3, §2.4, last points). The cancelled receive
   discards messages already transferred, and they wait out the lock. This is unlikely here:
   - no host stopped;
   - four services lost deliveries at the same second;
   - back pressure needs more than 1000 envelopes queued locally on one listener.

   Every way into this path logs at Information or above (§2.3).
4. **H4: the emulator counted a delivery it never transferred.** This is an internal emulator fault. It would show as a
   delivery 2 with no Microsoft-Azure-Amqp transfer or release for that subscription's link in the minute before.

The facts so far favour H1. The simultaneous losses on four subscriptions of two topics, published together by
Editorial, fit a burst of transfers from the emulator landing in windows (b) and (c).

## 4. Showing the cause from a run

### 4.1 Read what the existing logs already hold (Task 1; no code)

The logs of #594's shard 3 and of the shard 3 run after #595 hold lines at Information and above for every service.
Search each, within ±70 s of each late delivery, for:

- `Marked listener at`, `Stopped message listener at`, `Pausing message listening at`, `Paused listener at`,
  `has terminally faulted`, `Started message listening at` (a restart): **H2**;
- `Error while trying to retrieve messages from Azure Service Bus`, `does not exist (consecutive failures`: **H3**;
- `Discarding a duplicate delivery of envelope`: §2.5, the log-line case.

From the receive log, list every line with `delivery` ≥ 2, together with its latency (received minus enqueued). Split
them into those below the lock (< 55 s) and those at or above it. An early delivery 2 with no delivery 1 means the
emulator honours a release at once, so the late ones need something more than H1's window (a).

### 4.2 Experiments against the emulator (Task 2; test code)

There is a new test class, `tests/Integration.Tests/ServiceBusReceiveLinkTests.cs`. It uses `Broker.ConnectAsync`'s
shared client and administration client, and a subscription of its own on an existing topic, created as
`Broker.BindQueueAsync` creates one:
- with a unique name, and removed at the end;
- with `CreateSubscriptionOptions.LockDuration` set to 10 s if the emulator accepts it, or else the default. Each
  experiment reads the lock it got back from `GetSubscriptionAsync` and times against that.

Each experiment sends its own messages with `Broker.SendThroughAsync`, using an event type and payload that an existing
`Broker` test already sends. The services' own subscriptions get them too, as they get every test's events.

- **E1a: how the emulator treats `Released`.** This is deterministic.
  - A receiver with `PrefetchCount = 5` and PeekLock.
  - Send 3 messages, then call `ReceiveMessagesAsync(1, 5 s)`: one returns, and the other two sit in the link's cache.
  - `CloseAsync` the receiver. `CloseInternal` releases the cached two (§2.4, `ReceivingAmqpLink.CloseInternal`).
  - Then a new receiver with prefetch 0 receives in a loop for up to the lock plus 20 s.
  - Record, for each of the two, when it came back and its `DeliveryCount`.
  - The prediction under H1 is that they come back at or after the lock, with delivery count 2.
- **E1b: does the emulator send onto idle credit?**
  - A receiver with prefetch 0. `ReceiveMessagesAsync(20, 1 s)` returns empty.
  - Send one message, then wait 2 s **without** a receive call.
  - Then receive in a loop for up to the lock plus 20 s. Record when it came back and its `DeliveryCount`.
  - There are three outcomes:
    - (i) returned by the next receive with delivery count 1: the emulator does not send onto idle credit, so window
      (a) does not exist;
    - (ii) returned at once with delivery count 2: it was sent, released and made available again;
    - (iii) returned at or after the lock with delivery count 2: it was sent, released and held. This is H1 as stated.
- **E1c: what prefetch changes.** The same as E1b, with `PrefetchCount = 20`. The prediction, from §2.4 line 1028: the
  next receive returns it, with delivery count 1.

Each experiment asserts its prediction. A failed prediction is the finding, and its message names the outcome seen.
The test is then changed to pin what was seen, the spec is amended in the PR, and the ranking in §3 moves. An outcome
the experiments pin is no behaviour of ours. They stay as the reproduction that goes upstream (§5.3).

### 4.3 Tracing the receive links in a run (Task 3; test code, off unless asked)

`AspireFixture` reads a variable, `PHARMA_SERVICE_BUS_TRACE`, from the test process. When it names a directory, the
fixture gives every service host, and nothing else, the following environment. These are the runtime's own EventPipe
variables, so no code in `src` changes:

- `DOTNET_EnableEventPipe=1`;
- `DOTNET_EventPipeOutputPath=<directory>/<service>.nettrace`;
- `DOTNET_EventPipeOutputStreaming=1`, so a host that is killed at the end of the run leaves a readable file;
- `DOTNET_EventPipeConfig=Azure-Messaging-ServiceBus:0xFFFFFFFFFFFFFFFF:5,Microsoft-Azure-Amqp:0xFFFFFFFFFFFFFFFF:5`;
- `Logging__LogLevel__Wolverine.AzureServiceBus=Debug` and `Logging__LogLevel__Wolverine.Transports=Debug`.

The fixture also writes the `messaging` resource's (the emulator's) log lines to `<directory>/messaging.log` as they
come, through `ResourceLoggerService.WatchAsync`, as `ServiceLogs` does for the services. Without the variable, the
fixture does exactly what it does today.

A service host that restarts during the run (`ComplianceRestart`) overwrites its file. Note it when reading. The pair
in §4.4 restarts no host.

### 4.4 The reproduction run (Task 4; no code)

- Make a scratch branch from **21860b49** (main before #595, where the pair reproduced 79 late deliveries).
- Cherry-pick Tasks 2 and 3 onto it.
- Run `DemoSeederTests` and `EditorialRepublishTests` together, with `PHARMA_SERVICE_BUS_TRACE` set and E1a–E1c
  included.
- If that run shows nothing late, use the full shard 3 at the current head, which had 16.

Read the traces with a throwaway reader, which is not committed. It is a console app in the scratchpad that references
`Microsoft.Diagnostics.Tracing.TraceEvent` and prints, per `.nettrace`, the timestamp, provider, event id and payload
of each event. With it:

1. Take each late envelope from the receive log: its subscription, its Service Bus message id, its enqueue time and the
   time of its delivery 2.
2. In that service's trace, find the subscription's receive link. Microsoft-Azure-Amqp event 4 (`attach link`) names
   the link and its address, `<topic>/Subscriptions/<subscription>`.
3. Between the enqueue time and 60 s before delivery 2, look at that link for:
   - **H1**: event 17 (`received message`) followed by event 6 with `state=Released`, with no event 8 of the SDK
     returning a message at that moment. The release falls in a window of §2.4, which the gap between the SDK's events
     8 and 7 on that link shows. One release on the link per late delivery, about 60 s before it, names the cause.
   - **H3**: Microsoft-Azure-Amqp event 9 (`detach link`), or SDK event 38 or 37, on the link.
   - **H2**: SDK event 115 (a receive cancelled), with Wolverine's Information lines of §4.1.
   - **H4**: none of these, and no transfer on the link in that window.
4. `messaging.log` is the emulator's side. Quote what it logged at those moments, whatever its verbosity allows.

The PR quotes:
- the counts: late deliveries, releases, detaches and cancellations;
- for two envelopes, the matching lines from the receive log and the trace.

## 5. Fixes, by cause

### 5.1 H1 confirmed: listeners prefetch one batch (our configuration; Task 5)

**Dropped after Task 2, reinstated after Task 4.** E1b tested a release after an empty receive. The traced reproduction showed the variant E1b missed: the credit a *partial* batch leaves open. Six messages sent onto it 42 ms after a batch of 14 were released, and came back as delivery 2 exactly 60 s later. In all, the run had about 900 releases and 39 late deliveries. The emulator gives most releases back at once (E1a), but holds some for the lock. With this prefetch the same run had 0 releases and 0 late deliveries.

Set a transport-wide prefetch equal to the receive size, `serviceBus.PrefetchCount(20)` in `AddMessaging`, beside
`SystemQueuesAreEnabled(false)`. The comment says why, in short:
- with prefetch 0, a delivery that arrives while no receive is waiting is released, which costs a lock period on the
  emulator (§2.4);
- with a prefetch, the link caches it, and the next receive takes it.

20 is Wolverine's `MaximumMessagesToReceive`. Each receive can then take a whole cached batch, and no more messages age
against their lock in the cache than one inbox write takes to store. The durable inbox completes them right after that
write.

What it changes beyond that, and why that is acceptable:

- **At most 20 messages per subscription and service sit locked in the client.** Before, none did. A message locked in
  one replica's cache is not given to another replica until the lock lapses. Today every service runs one replica, so
  nothing competes for it.
- **A stopping listener releases its cache when it closes the link** (`CloseInternal`). The emulator, if E1a shows that
  it holds released messages, delays those for a lock period on a stop. A stop is rare, and the integration waits'
  90 s already allow for it.
- **Wolverine reports `InFlightLimit = 20`** for the endpoint (GH-4199). This is a metric only.

ADR 0053 gets an amendment for this (Task 6).

### 5.2 H2 or H3: no change in our code

- **H2:** a listener stop is a host stop, back pressure or a pause. All of these are Wolverine's or the operator's
  decisions. The loss on a cancelled receive is in Microsoft.Azure.Amqp.
- **H3:** link detaches are the emulator's or the network's.

Either way, the integration waits keep their 90 s (§5.3). The upstream report (§5.3) carries the evidence. For H2 the
report goes to `Azure/azure-amqp`: a cancelled `ReceiveMessagesAsync` drops messages that were already transferred,
instead of releasing them.

### 5.3 Upstream, and the note beside `Broker.DeliveryTimeout` (Task 7)

Whatever the cause, part of it lies upstream:
- the emulator's handling of `Released`, if E1a shows it holding the message for the lock;
- the SDK leaving on-demand credit outstanding after a non-session receive. It drains a session link but not this one.

The PR body drafts one report for each, for the developer to file:
- the emulator's: `Azure/azure-service-bus-emulator-installer`;
- the SDK's: `Azure/azure-sdk-for-net`, label `Service Bus`.

Each report carries E1a–E1c as the reproduction: the code, the versions, and the outcome seen. No session files an
issue in another organisation's repository.

`Broker.DeliveryTimeout` stays 90 s. Its comment adds:
- the mechanism this run named, and the experiment class that reproduces it;
- that 90 s covers one lock period plus redelivery, which a delivery released or cut off in a stop still needs after
  Task 5.

### 5.4 H4: emulator only

This is the same as the emulator half of §5.3, with the run's evidence instead of E1a. Nothing changes in our code.

## 6. Production: can a real Standard namespace lose a first delivery the same way?

- **The client side is the same everywhere.** The SDK and AMQP code of §2.4 does not depend on the broker. With prefetch
  0, a real namespace's transfer that lands in a window with no waiter is released too.
  - What a Standard namespace does with `Released` is not verified here, since no namespace exists yet. If it treats it
    like an abandon, the message comes back at once with its delivery count raised: no minute's delay. But each such
    release spends one of the subscription's 20 deliveries, and under sustained churn that could dead-letter a message
    natively.
  - Task 5's prefetch removes those releases on a real namespace as well, so this question goes away with it.
- **A receive cancelled mid-batch leaves its messages locked for the full lock period on any broker** (§2.4, verified in
  the code). In production that means a delay of up to one minute for the few messages in flight when a service host
  stops or a listener pauses: a rolling deployment, a scale-in, back pressure or an inbox outage. Task 5 does not change
  this for messages inside a receive call. It does change it for messages in the cache, which are released at close.
- **So a minute's delay can happen in production, at a stop or a pause.** This is a product question, and it goes to
  the owner (§8, D1). No task here depends on the answer.

## 7. Plan

1. Task 1 reads the logs we already have, which may rule H2 and H3 in or out at no cost.
2. Tasks 2 and 3 add the experiments and the opt-in trace (test code only).
3. Task 4 runs them and names the cause in the PR.
4. Task 5 (if H1) changes the transport's prefetch, red first.
5. Tasks 6 and 7 record the decision and the upstream half.

The issue is done when the PR names the cause with quoted evidence and fixes our part red first, and when the owner has
D1.

## 8. Decisions for the owner

- **D1 (needs:decision).** A service host stop or a listener pause (a rolling deployment, a scale-in, back pressure, an
  inbox outage) can hold the messages its receive had in flight for one full lock period. That is 60 s by default, on
  a real namespace too (§6).
  - Do we accept up to one minute's delay for those messages and record it in ADR 0053?
  - Or do we shorten the subscriptions' `LockDuration` in `MessagingTopology` (for example to 30 s)? The durable inbox
    completes a message right after storing it, so a shorter lock only costs a redelivery, which the inbox discards as
    a duplicate, when an inbox write takes longer than the lock.

## 9. Tasks (one commit each; scope `integration` unless noted)

### Task 1: read the existing logs (no commit)

Do §4.1 for #594's shard 3 and for the shard 3 run after #595. Put the counts and any matching lines in the PR under
`## Investigation`.

### Task 2: `test(integration): reproduce how the emulator treats a released delivery`

Add `ServiceBusReceiveLinkTests` with E1a, E1b and E1c (§4.2):

- `A_delivery_released_by_its_receiver_comes_back_only_after_its_lock`, which predicts H1's outcome;
- `A_message_sent_while_no_receive_waits_comes_back_after_its_lock_as_delivery_2`, which predicts outcome (iii);
- `A_prefetching_receiver_returns_a_message_sent_while_no_receive_waits_on_its_first_delivery`.

These tests observe third-party behaviour: they assert a prediction, and their first run is the experiment.

- Quote that run in the PR under `## Investigation`.
- A prediction that fails is changed to pin the outcome seen, and §3 is amended in the same commit.
- They touch `tests/` only. Each experiment lasts at most the lock plus 20 s.

### Task 3: `test(integration): trace the services' receive links when asked`

- **Red first.** Add a pure helper, `ServiceBusTrace` (in `tests/Integration.Tests`):
  - `ServiceBusTrace.EnvironmentFor(string service, string directory)` returns the environment of §4.3;
  - `ServiceBusTrace.Directory(string? variable)` returns none for a blank or missing variable.
- Its tests, in `ServiceBusTraceTests` (no app started, like `DeliveryDiagnosisPositionTests`):
  - `Without_the_variable_no_service_is_traced`;
  - `With_the_variable_each_service_writes_its_own_trace_file`: the file is `<directory>/<service>.nettrace`;
  - `The_trace_enables_both_Service_Bus_providers_at_Verbose`;
  - `The_trace_raises_Wolverines_transport_categories_to_Debug`.
- Expected red: `CS0103: The name 'ServiceBusTrace' does not exist`.
- **Green.** `AspireFixture.InitializeAsync` applies the environment to each service in its existing loop, after the
  receive log's line, and creates the directory. It also writes `messaging.log` (§4.3).
- Nothing changes when the variable is unset. The CI workflows do not set it.

### Task 4: the reproduction run (no commit)

Do §4.4. Under `## Investigation` in the PR, put:
- the hypothesis named;
- the counts;
- two envelopes traced end to end.

Attach the `.nettrace` files and `messaging.log` to the PR as an archive, or name where they are kept. If the run names
H2, H3 or H4, skip Tasks 5 and 6, and Task 7 carries the outcome.

### Task 5 (H1 only): `fix(host): Service Bus listeners prefetch one batch`

- **Red.** Add `A_service_prefetches_one_receive_batch_on_every_listener` to `tests/Host.Tests/MessagingStartupTests.cs`:
  - build the provider from `AddMessaging(emulator configuration, [])`;
  - resolve `WolverineOptions`;
  - expect `options.Transports.GetOrCreate<AzureServiceBusTransport>().PrefetchCount` to be 20.

  Expected red: `PrefetchCount should be 20 but was 0`. Quote it under `## Tests observed failing`.
- **Green.** `serviceBus.PrefetchCount(20)` in `src/Host/Wiring/Messaging.cs`, with the comment of §5.1. Then rerun §4.4
  without the trace, both on 21860b49 with this commit cherry-picked and on the head's shard 3. Quote the late count
  under `## How it was verified`: it is expected to be 0.

### Task 6 (H1 only): `docs(host): ADR 0053 records the listeners' prefetch`

Amend ADR 0053's "as built" with §5.1:
- the prefetch, why it is there, and the cost (up to 20 locked messages per subscription in a replica's cache);
- that the cache is released when a listener stops.

Name #596.

### Task 7: `test(integration): the delivery wait names what holds a delivery for its lock`

- Extend the comment on `Broker.DeliveryTimeout` (§5.3). The value stays 90 s.
- In the PR body, draft the upstream reports of §5.3, for the developer to file.

### Not a task

- Lengthening the inbox waits.
- Changing `MaximumWaitTime` or the idle delay.
- Turning on Wolverine's `Inline` mode. Its `ServiceBusProcessor` also receives with prefetch 0, through the same
  link code, and would lose the durable inbox (ADR 0053).
- Anything that raises a host's logging in a committed setting.

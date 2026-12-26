# Architecture

## Overview

`Trysac.SignalrPresenceHub` is a convergent multi-instance presence and room membership state machine, `PresenceNode`, with an ASP.NET Core layer on top. The node knows nothing about SignalR or Redis: it only uses `IBackplane`.

## ASP.NET Core layer

- `PresenceHub` turns the life of a SignalR connection into `Connect`, `Join`, `Leave` and `Disconnect`.
- `PresenceService` starts the node with the server, calls `Tick` twice per heartbeat interval and notifies clients. Each server tells only its own connections, by identifier and not by SignalR group, so nobody is told twice when SignalR has a Redis backplane too.
- Node events are raised outside the lock, so two threads may raise theirs in either order. The service reads the current state when it sends: the last update about a user and a room is always right.
- `RedisBackplane` carries the messages as JSON (`BackplaneJson`). Bytes that are not a message are ignored.
- The instance identifier is new in each start, because the sequence numbers begin again with the process.

## State Model

- Each `PresenceNode` owns its local connections (`_localConnections`) and maintains an per-instance replica (`_replicas[instanceId]`) for every remote node.
- A user is considered online when at least one connection belonging to that user exists on either the local node or any active remote replica.
- Room membership is tracked per connection. `UsersIn(room)` returns the ordinal-sorted distinct users who hold at least one connection in `room`.
- Events (`OnEvent`) fire only on user-level state transitions (`user_online`, `user_offline`, `user_joined`, `user_left`) and never expose connection identifiers.

## Replication Protocol

Nodes communicate over `IBackplane` using `BackplaneMessage` envelopes:

1. **`delta`**: Every local mutation increments the node's monotonic sequence counter (starting at 1) and broadcasts a `DeltaPayload` (`connect`, `disconnect`, `join`, `leave`).
   - Receivers ignore duplicate deltas (`Sequence <= LastSequence`).
   - If `Sequence > LastSequence + 1`, the receiver detects a gap and publishes a targeted `sync_request`.
2. **`sync_request`**: Sent when a node starts (`Start()`) or when a sequence gap or ahead-of-replica heartbeat is observed.
3. **`snapshot`**: The owner responds to a `sync_request` with its complete local connection table and current sequence number. Receivers replace their replica for that instance and emit only the net user-level transition events.
4. **`heartbeat`**: Sent by `Tick()` whenever `HeartbeatInterval` has elapsed. Remote replicas whose `LastSeen` timestamp is older than `InstanceTimeout` are removed during `Tick()`, emitting `user_left` and `user_offline` events with reason `instance_expired`.

## Concurrency

Each `PresenceNode` serializes state transitions under a single private lock (`_lock`) and invokes `OnEvent` subscribers and `IBackplane.Publish` calls outside the lock to prevent deadlocks.

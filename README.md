# Trysac.SignalrPresenceHub

Track user presence and room membership across server instances through a pluggable backplane, with sequence-checked deltas, snapshot resync and heartbeat expiry.

## Problem

Chat and collaboration applications scaled to multiple SignalR instances frequently report stale user presence status, showing users as online after an instance crashes or offline while they remain connected to another node. This occurs because standard backplanes only forward messages and do not reconcile internal application state. `Trysac.SignalrPresenceHub` maintains a convergent presence view across all nodes using an `IBackplane` interface, utilizing sequence-checked deltas, atomic snapshots, and heartbeat-based expiry to ensure system-wide consistency.

## Installation

The package is not on NuGet yet. Reference the project from the source (.NET 10 or newer):

```bash
git clone https://github.com/Trysac/u931-signalr-presence-hub
dotnet add <your-project>.csproj reference u931-signalr-presence-hub/src/Library.csproj
```

## Usage

In an ASP.NET Core application with several servers:

```csharp
using Trysac.SignalrPresenceHub;

builder.Services.AddPresence();
builder.Services.AddPresenceRedisBackplane("redis:6379"); // leave it out with a single server

app.MapHub<PresenceHub>("/presence").RequireAuthorization();
```

The client enters rooms and hears who comes and goes:

```js
connection.on("presence", ({ room, userId, present }) => { /* update the list of the room */ });
const users = await connection.invoke("JoinRoom", "lobby"); // ["ana", "ben"]
await connection.invoke("LeaveRoom", "lobby");
```

The user is the `UserIdentifier` of SignalR; a connection without one is closed. Every user may enter any room unless you
derive from `PresenceHub`, override `CanJoinAsync` and register it with `AddPresence<YourHub>()`. On the server, inject
`PresenceNode` to ask `IsOnline` or `UsersIn`.

Without SignalR, the node works alone:

```csharp
using Trysac.SignalrPresenceHub;

var backplane = new InMemoryBackplane();
var options = new PresenceOptions(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), () => DateTimeOffset.UtcNow);
using var nodeA = new PresenceNode("a", backplane, options);
using var nodeB = new PresenceNode("b", backplane, options);
nodeA.Start();
nodeB.Start();
nodeA.Connect("c1", "ana");
nodeA.Join("c1", "lobby");
```

## Public API

### ASP.NET Core
- `AddPresence(options)` and `AddPresence<THub>(options)`: register SignalR, the node and the service that starts it, sends its heartbeats and notifies clients.
- `AddPresenceRedisBackplane(configuration, channel)`: share presence through Redis publish/subscribe.
- `PresenceHub`: hub with `JoinRoom(room)`, `LeaveRoom(room)` and the overridable `CanJoinAsync(room)`.
- `PresenceUpdate(string Room, string UserId, bool Present)`: what clients receive in `presence`.
- `RedisBackplane : IBackplane`, and `BackplaneJson` to write a transport of your own.

### Core Classes
- `PresenceNode(string instanceId, IBackplane backplane, PresenceOptions options)`
  - `void Start()`: Initializes subscription and broadcasts a sync request.
  - `void Connect(string connectionId, string userId)`: Registers a connection and broadcasts state.
  - `void Disconnect(string connectionId)`: Removes a connection and broadcasts state.
  - `void Join(string connectionId, string room)`: Adds connection to room and broadcasts state.
  - `void Leave(string connectionId, string room)`: Removes connection from room and broadcasts state.
  - `void Tick()`: Sends heartbeats and expires stale remote instances.
  - `bool IsOnline(string userId)`: Checks if user has active connections globally.
  - `IReadOnlyList<string> UsersIn(string room)`: Returns sorted list of users in a room.
  - `bool IsInRoom(string userId, string room)`: Checks if a user is in a room globally.
  - `IReadOnlyList<string> LocalConnectionsIn(string room)`: Returns the connections of this server in a room.
  - `PresenceSnapshot Snapshot()`: Returns an immutable snapshot of all connections and rooms.
  - `event Action<PresenceEvent>? OnEvent`: Invoked on state transitions.
- `IBackplane`: Interface for pub/sub transport.
- `InMemoryBackplane : IBackplane`: Test-oriented implementation with `DuplicateNext()`, `DropNext()`, `Hold()`, and `Release()` for fault injection.

### Options & Types
- `PresenceOptions(TimeSpan HeartbeatInterval, TimeSpan InstanceTimeout, Func<DateTimeOffset> Clock, int MaxConnections = 10_000, int MaxRoomsPerConnection = 100)`
- `PresenceEvent(string Kind, string Room, string UserId, string Reason)`
- `PresenceException`: Thrown for `duplicate_connection`, `unknown_connection`, `invalid_name`, `too_many_rooms`, `capacity`, `not_started`.

## Limits

- Redis publish/subscribe keeps nothing. A message lost in a cut is repaired with the next heartbeat (5 seconds by default), and a crashed server loses its users after the timeout (15 seconds).
- The clients of a server are notified one room change at a time. A client that does not read delays the others by up to 5 seconds per change, until SignalR closes it.
- It has been tested with two servers and one Redis; its performance has not been measured.

## Why not SignalR Groups?

SignalR groups are transport-only mechanisms designed for message broadcasting. They cannot be queried to list active members, they do not reconcile state across server restarts or crashes, and they lack visibility into user presence, making them unsuitable for building collaborative presence features.

## Security

See [docs/SECURITY.md](docs/SECURITY.md) for details on the threat model and input validation limits.

# Integrate with SignalR and Redis in the same package

Status: accepted
Date: 2026-12-26

## Context

The package was named after SignalR but only had the state machine: each application had to write the hub, the heartbeat
timer and the transport between servers, which is where the mistakes happen.

## Decision

Add the hub, the hosted service and a Redis backplane to the same package, with a reference to the ASP.NET Core shared
framework and to StackExchange.Redis.

## Consequences

- An application needs two lines to have presence.
- Who only wants the state machine also gets both dependencies. If that becomes a real case, the layer moves to a package
  of its own: the node does not reference it.

# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project
adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

### Added

- `PresenceHub`, `AddPresence` and `AddPresenceRedisBackplane`: presence as a real SignalR hub, shared between servers through Redis.
- `PresenceNode.IsInRoom` and `LocalConnectionsIn`.
- Added `PresenceNode`, `IBackplane`, `InMemoryBackplane`, `PresenceOptions`, `PresenceEvent`, `PresenceSnapshot`, and `PresenceException` for multi-instance SignalR presence and room tracking.
- Initial project structure from the factory utility template.

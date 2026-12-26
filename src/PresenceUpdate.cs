namespace Trysac.SignalrPresenceHub;

/// <summary>What clients receive when somebody enters or leaves a room they are in.</summary>
/// <param name="Room">Room name.</param>
/// <param name="UserId">User whose membership changed.</param>
/// <param name="Present">Whether the user is in the room now. Two quick changes may arrive as two equal updates; the last one is always right.</param>
public sealed record PresenceUpdate(string Room, string UserId, bool Present);

using Microsoft.AspNetCore.SignalR;

namespace Trysac.SignalrPresenceHub;

/// <summary>SignalR hub that records its connections in the <see cref="PresenceNode"/> of the server.</summary>
/// <remarks>Clients call <c>JoinRoom</c> and <c>LeaveRoom</c>, and listen to <see cref="UpdateMethod"/>. Derive from this class to decide who enters each room.</remarks>
/// <param name="node">Presence node of this server.</param>
public class PresenceHub(PresenceNode node) : Hub
{
    /// <summary>Client method that receives each <see cref="PresenceUpdate"/>.</summary>
    public const string UpdateMethod = "presence";

    /// <summary>Registers the connection, or closes it when it has no user identifier or the server is full.</summary>
    /// <returns>A task that ends when the connection is registered.</returns>
    public override Task OnConnectedAsync()
    {
        try
        {
            node.Connect(Context.ConnectionId, Context.UserIdentifier ?? string.Empty);
        }
        catch (PresenceException)
        {
            Context.Abort();
        }

        return base.OnConnectedAsync();
    }

    /// <summary>Removes the connection from its rooms.</summary>
    /// <param name="exception">Error that closed the connection, if any.</param>
    /// <returns>A task that ends when the connection is removed.</returns>
    public override Task OnDisconnectedAsync(Exception? exception)
    {
        try
        {
            node.Disconnect(Context.ConnectionId);
        }
        catch (PresenceException refused) when (refused.Code == "unknown_connection")
        {
            // It was refused in OnConnectedAsync and never registered.
        }

        return base.OnDisconnectedAsync(exception);
    }

    /// <summary>Enters a room.</summary>
    /// <param name="room">Room name.</param>
    /// <returns>The users in the room, the caller included.</returns>
    /// <exception cref="HubException">The room was refused; the message is <c>forbidden</c> or the code of the <see cref="PresenceException"/>.</exception>
    public async Task<IReadOnlyList<string>> JoinRoom(string room)
    {
        if (!await CanJoinAsync(room).ConfigureAwait(false))
        {
            throw new HubException("forbidden");
        }

        try
        {
            node.Join(Context.ConnectionId, room);
            return node.UsersIn(room);
        }
        catch (PresenceException refused)
        {
            throw new HubException(refused.Code);
        }
    }

    /// <summary>Leaves a room.</summary>
    /// <param name="room">Room name.</param>
    /// <exception cref="HubException">The room name is not valid; the message is the code of the <see cref="PresenceException"/>.</exception>
    public void LeaveRoom(string room)
    {
        try
        {
            node.Leave(Context.ConnectionId, room);
        }
        catch (PresenceException refused)
        {
            throw new HubException(refused.Code);
        }
    }

    /// <summary>Decides whether the caller may enter a room. By default every connected user may.</summary>
    /// <param name="room">Room name as the client sent it, not validated yet.</param>
    /// <returns><c>true</c> to let the caller in.</returns>
    protected virtual Task<bool> CanJoinAsync(string room) => Task.FromResult(true);
}

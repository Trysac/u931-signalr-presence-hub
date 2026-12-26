using System.Threading.Channels;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Trysac.SignalrPresenceHub;

/// <summary>Starts the node with the server, sends its heartbeats and tells the clients of this server who enters and leaves their rooms.</summary>
internal sealed partial class PresenceService<THub>(
    PresenceNode node,
    PresenceOptions options,
    IHubContext<THub> hub,
    ILogger<PresenceService<THub>> logger) : BackgroundService
    where THub : PresenceHub
{
    private static readonly TimeSpan _sendTimeout = TimeSpan.FromSeconds(5);

    private readonly Channel<PresenceEvent> _events =
        Channel.CreateUnbounded<PresenceEvent>(new UnboundedChannelOptions { SingleReader = true });

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        node.OnEvent += Enqueue;
        node.Start();
        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        node.OnEvent -= Enqueue;
        await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(TickAsync(stoppingToken), NotifyAsync(stoppingToken));

    private void Enqueue(PresenceEvent change)
    {
        if (change.Room.Length > 0)
        {
            _events.Writer.TryWrite(change);
        }
    }

    private async Task TickAsync(CancellationToken stoppingToken)
    {
        // Twice per interval: a timer that fires a little early would otherwise skip a heartbeat.
        using var timer = new PeriodicTimer(options.HeartbeatInterval / 2);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
        {
            try
            {
                node.Tick();
            }
            catch (Exception error)
            {
                LogTickFailed(logger, error);
            }
        }
    }

    private async Task NotifyAsync(CancellationToken stoppingToken)
    {
        await foreach (PresenceEvent change in _events.Reader.ReadAllAsync(stoppingToken).ConfigureAwait(false))
        {
            // Two threads may raise their events in either order, so the state is read here and not taken from the event.
            var update = new PresenceUpdate(change.Room, change.UserId, node.IsInRoom(change.UserId, change.Room));
            IReadOnlyList<string> connections = node.LocalConnectionsIn(change.Room);
            if (connections.Count == 0)
            {
                continue;
            }

            try
            {
                // Every server does this for its own connections, so none is told twice.
                await hub.Clients.Clients(connections)
                    .SendAsync(PresenceHub.UpdateMethod, update, stoppingToken)
                    .WaitAsync(_sendTimeout, stoppingToken)
                    .ConfigureAwait(false);
            }
            catch (Exception error) when (error is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
            {
                LogSendFailed(logger, error);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The presence heartbeat failed; it will be tried again.")]
    private static partial void LogTickFailed(ILogger logger, Exception error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A presence update did not reach every client in time.")]
    private static partial void LogSendFailed(ILogger logger, Exception error);
}

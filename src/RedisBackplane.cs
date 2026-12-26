using StackExchange.Redis;

namespace Trysac.SignalrPresenceHub;

/// <summary><see cref="IBackplane"/> over Redis publish/subscribe.</summary>
/// <remarks>Redis does not keep messages. What is lost while the connection is down is recovered with the next heartbeat, which shows the gap in the sequence.</remarks>
public sealed class RedisBackplane : IBackplane
{
    /// <summary>Channel used when none is given.</summary>
    public const string DefaultChannel = "signalr-presence";

    private readonly ISubscriber _subscriber;
    private readonly RedisChannel _channel;

    /// <summary>Creates a backplane over an open connection, which the caller owns.</summary>
    /// <param name="connection">Redis connection.</param>
    /// <param name="channel">Channel shared by the servers of one application.</param>
    public RedisBackplane(IConnectionMultiplexer connection, string channel = DefaultChannel)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentException.ThrowIfNullOrWhiteSpace(channel);
        _subscriber = connection.GetSubscriber();
        _channel = RedisChannel.Literal(channel);
    }

    /// <inheritdoc />
    public void Publish(BackplaneMessage message) =>
        _subscriber.Publish(_channel, BackplaneJson.Write(message), CommandFlags.FireAndForget);

    /// <inheritdoc />
    public IDisposable Subscribe(Action<BackplaneMessage> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ChannelMessageQueue queue = _subscriber.Subscribe(_channel);
        queue.OnMessage(received =>
        {
            if (BackplaneJson.Read((byte[]?)received.Message) is { } message)
            {
                handler(message);
            }
        });
        return new Subscription(queue);
    }

    private sealed class Subscription(ChannelMessageQueue queue) : IDisposable
    {
        public void Dispose() => queue.Unsubscribe(CommandFlags.FireAndForget);
    }
}

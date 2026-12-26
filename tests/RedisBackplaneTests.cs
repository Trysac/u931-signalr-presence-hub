using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Trysac.SignalrPresenceHub.Tests;

/// <summary>Runs only when <c>PRESENCE_TEST_REDIS</c> names a server, such as <c>localhost:6379</c>.</summary>
public sealed class RedisBackplaneTests
{
    private static readonly PresenceOptions _options =
        new(TimeSpan.FromMilliseconds(100), TimeSpan.FromSeconds(5), () => DateTimeOffset.UtcNow);

    [RedisFact]
    public async Task TwoServersShareTheirUsersThroughRedis()
    {
        string channel = $"presence-test-{Guid.NewGuid():N}";
        await using ServiceProvider first = Services(channel);
        await using ServiceProvider second = Services(channel);
        PresenceNode a = first.GetRequiredService<PresenceNode>();
        PresenceNode b = second.GetRequiredService<PresenceNode>();
        a.Start();
        a.Connect("c0", "early");
        b.Start();
        await Until(() => b.IsOnline("early"));

        a.Connect("c1", "ana");
        a.Join("c1", "lobby");
        await Until(() => b.UsersIn("lobby").SequenceEqual(["ana"]));

        // A repeated sequence number is ignored.
        IBackplane other = first.GetRequiredService<IBackplane>();
        other.Publish(new BackplaneMessage("delta", a.InstanceId, 2, new DeltaPayload("leave", "c1", "", "lobby")));
        a.Connect("c2", "ben");
        a.Join("c2", "lobby");
        await Until(() => b.UsersIn("lobby").SequenceEqual(["ana", "ben"]));

        a.Disconnect("c1");
        await Until(() => !b.IsOnline("ana"));
    }

    private static ServiceProvider Services(string channel) => new ServiceCollection()
        .AddLogging()
        .AddPresence(_options)
        .AddPresenceRedisBackplane(RedisFactAttribute.Server!, channel)
        .BuildServiceProvider();

    private static async Task Until(Func<bool> condition)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!condition())
        {
            await Task.Delay(20, limit.Token);
        }
    }

    private sealed class RedisFactAttribute : FactAttribute
    {
        public RedisFactAttribute() => Skip = Server is null ? "PRESENCE_TEST_REDIS is not set" : null;

        public static string? Server => Environment.GetEnvironmentVariable("PRESENCE_TEST_REDIS");
    }
}

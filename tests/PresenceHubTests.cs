using System.Threading.Channels;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Trysac.SignalrPresenceHub.Tests;

/// <summary>The hub inside real servers on the loopback interface, with real SignalR clients.</summary>
public sealed class PresenceHubTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task ClientsOfTwoServersSeeWhoEntersAndLeavesTheirRoom()
    {
        var backplane = new InMemoryBackplane();
        await using WebApplication first = await StartServer(backplane);
        await using WebApplication second = await StartServer(backplane);
        await using Client ana = await Client.Connect(first, "ana");
        await using Client ben = await Client.Connect(second, "ben");

        Assert.Equal(["ana"], await ana.Join("lobby"));
        Assert.Equal(new PresenceUpdate("lobby", "ana", true), await ana.Next());

        Assert.Equal(["ana", "ben"], await ben.Join("lobby"));
        Assert.Equal(new PresenceUpdate("lobby", "ben", true), await ana.Next());

        await ben.Connection.InvokeAsync("LeaveRoom", "lobby");
        Assert.Equal(new PresenceUpdate("lobby", "ben", false), await ana.Next());
    }

    [Fact]
    public async Task AClosedConnectionLeavesItsRoomsOnEveryServer()
    {
        var backplane = new InMemoryBackplane();
        await using WebApplication first = await StartServer(backplane);
        await using WebApplication second = await StartServer(backplane);
        await using Client ana = await Client.Connect(first, "ana");
        Client ben = await Client.Connect(second, "ben");
        await ana.Join("lobby");
        await ana.Next();
        await ben.Join("lobby");
        await ana.Next();

        await ben.DisposeAsync();

        Assert.Equal(new PresenceUpdate("lobby", "ben", false), await ana.Next());
        Assert.False(first.Services.GetRequiredService<PresenceNode>().IsOnline("ben"));
    }

    [Fact]
    public async Task AServerThatStopsAnsweringLosesItsUsers()
    {
        var backplane = new InMemoryBackplane();
        var fast = new PresenceOptions(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(600), () => DateTimeOffset.UtcNow);
        await using WebApplication server = await StartServer(backplane, fast);
        await using Client ana = await Client.Connect(server, "ana");
        await ana.Join("lobby");
        await ana.Next();

        // A node without a server to call Tick on it: it never sends a heartbeat, like a process that crashed.
        using var crashed = new PresenceNode("crashed", backplane, fast);
        crashed.Start();
        crashed.Connect("c1", "ben");
        crashed.Join("c1", "lobby");

        Assert.Equal(new PresenceUpdate("lobby", "ben", true), await ana.Next());
        Assert.Equal(new PresenceUpdate("lobby", "ben", false), await ana.Next());
    }

    [Fact]
    public async Task AConnectionWithoutUserIsClosed()
    {
        await using WebApplication server = await StartServer(new InMemoryBackplane());
        await using HubConnection connection = Client.Build(server, user: null);
        var closed = new TaskCompletionSource();
        connection.Closed += _ =>
        {
            closed.TrySetResult();
            return Task.CompletedTask;
        };

        try
        {
            await connection.StartAsync();
        }
        catch (Exception error) when (error is IOException or HubException or OperationCanceledException or InvalidOperationException)
        {
            // The server may close before the client considers itself connected.
            closed.TrySetResult();
        }

        await closed.Task.WaitAsync(_patience);
        Assert.Empty(server.Services.GetRequiredService<PresenceNode>().Snapshot().OnlineUsers);
    }

    [Fact]
    public async Task ADerivedHubDecidesWhoEntersARoom()
    {
        await using WebApplication server = await StartServer<StaffHub>(new InMemoryBackplane());
        await using Client ana = await Client.Connect(server, "ana");

        HubException refused = await Assert.ThrowsAsync<HubException>(() => ana.Join("staff"));

        Assert.Contains("forbidden", refused.Message, StringComparison.Ordinal);
        Assert.Equal(["ana"], await ana.Join("lobby"));
    }

    [Theory]
    [InlineData("JoinRoom")]
    [InlineData("LeaveRoom")]
    public async Task AnInvalidRoomIsRefusedWithItsCode(string method)
    {
        await using WebApplication server = await StartServer(new InMemoryBackplane());
        await using Client ana = await Client.Connect(server, "ana");

        HubException refused = await Assert.ThrowsAsync<HubException>(() => ana.Connection.InvokeAsync(method, ""));

        Assert.Contains("invalid_name", refused.Message, StringComparison.Ordinal);
    }

    private static Task<WebApplication> StartServer(IBackplane backplane, PresenceOptions? options = null) =>
        StartServer<PresenceHub>(backplane, options);

    private static async Task<WebApplication> StartServer<THub>(IBackplane backplane, PresenceOptions? options = null)
        where THub : PresenceHub
    {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton(backplane);
        builder.Services.AddSingleton<IUserIdProvider, UserFromQuery>();
        builder.Services.AddPresence<THub>(options);
        WebApplication server = builder.Build();
        server.MapHub<THub>("/presence");
        await server.StartAsync();
        return server;
    }

    private sealed class StaffHub(PresenceNode node) : PresenceHub(node)
    {
        protected override Task<bool> CanJoinAsync(string room) => Task.FromResult(room != "staff");
    }

    /// <summary>Stands for the authentication of a real application.</summary>
    private sealed class UserFromQuery : IUserIdProvider
    {
        public string? GetUserId(HubConnectionContext connection) => connection.GetHttpContext()?.Request.Query["user"];
    }

    private sealed class Client : IAsyncDisposable
    {
        private readonly Channel<PresenceUpdate> _updates = Channel.CreateUnbounded<PresenceUpdate>();

        private Client(HubConnection connection)
        {
            Connection = connection;
            connection.On<PresenceUpdate>(PresenceHub.UpdateMethod, update => _updates.Writer.TryWrite(update));
        }

        public HubConnection Connection { get; }

        public static HubConnection Build(WebApplication server, string? user) =>
            new HubConnectionBuilder()
                .WithUrl($"{server.Urls.First()}/presence{(user is null ? "" : $"?user={user}")}", HttpTransportType.WebSockets)
                .Build();

        public static async Task<Client> Connect(WebApplication server, string user)
        {
            var client = new Client(Build(server, user));
            await client.Connection.StartAsync();
            return client;
        }

        public Task<string[]> Join(string room) => Connection.InvokeAsync<string[]>("JoinRoom", room);

        public async Task<PresenceUpdate> Next() => await _updates.Reader.ReadAsync().AsTask().WaitAsync(_patience);

        public ValueTask DisposeAsync() => Connection.DisposeAsync();
    }
}

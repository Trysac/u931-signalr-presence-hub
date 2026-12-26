using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Trysac.SignalrPresenceHub;

/// <summary>Registers presence in an ASP.NET Core application.</summary>
public static class PresenceServiceCollectionExtensions
{
    /// <summary>Adds SignalR, the <see cref="PresenceNode"/> of this server and the service that runs it. Map the hub with <c>app.MapHub&lt;PresenceHub&gt;(path)</c>.</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="options">Options, or <c>null</c> for a heartbeat every 5 seconds and a timeout of 15.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddPresence(this IServiceCollection services, PresenceOptions? options = null) =>
        services.AddPresence<PresenceHub>(options);

    /// <summary>Adds presence with a hub derived from <see cref="PresenceHub"/>.</summary>
    /// <typeparam name="THub">Hub that the application maps.</typeparam>
    /// <param name="services">Service collection.</param>
    /// <param name="options">Options, or <c>null</c> for a heartbeat every 5 seconds and a timeout of 15.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddPresence<THub>(this IServiceCollection services, PresenceOptions? options = null)
        where THub : PresenceHub
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSignalR();
        services.AddSingleton(options ?? new PresenceOptions(
            TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15), () => DateTimeOffset.UtcNow));
        services.TryAddSingleton<IBackplane, InMemoryBackplane>();

        // A new identifier per start: the sequence numbers of a node begin again with the process.
        services.AddSingleton(provider => new PresenceNode(
            Guid.NewGuid().ToString("N"),
            provider.GetRequiredService<IBackplane>(),
            provider.GetRequiredService<PresenceOptions>()));
        services.AddHostedService<PresenceService<THub>>();
        return services;
    }

    /// <summary>Shares presence between servers through Redis publish/subscribe. Without it, each server only knows its own connections.</summary>
    /// <param name="services">Service collection.</param>
    /// <param name="configuration">StackExchange.Redis configuration, such as <c>redis:6379</c>.</param>
    /// <param name="channel">Channel shared by the servers of one application.</param>
    /// <returns>The same collection.</returns>
    public static IServiceCollection AddPresenceRedisBackplane(
        this IServiceCollection services, string configuration, string channel = RedisBackplane.DefaultChannel)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(configuration);
        services.TryAddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(configuration));
        services.Replace(ServiceDescriptor.Singleton<IBackplane>(provider =>
            new RedisBackplane(provider.GetRequiredService<IConnectionMultiplexer>(), channel)));
        return services;
    }
}

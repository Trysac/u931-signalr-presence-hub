using System.Text.Json;
using System.Text.Json.Serialization;

namespace Trysac.SignalrPresenceHub;

/// <summary>JSON form of <see cref="BackplaneMessage"/>, for backplanes that leave the process.</summary>
public static partial class BackplaneJson
{
    /// <summary>Writes a message as UTF-8 JSON.</summary>
    /// <param name="message">Message to write.</param>
    /// <returns>The JSON bytes.</returns>
    public static byte[] Write(BackplaneMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        var wire = new Wire(
            message.Kind,
            message.InstanceId,
            message.Sequence,
            message.Payload as DeltaPayload,
            message.Payload as SnapshotPayload,
            message.Payload as SyncRequestPayload);
        return JsonSerializer.SerializeToUtf8Bytes(wire, WireContext.Default.Wire);
    }

    /// <summary>Reads a message written by <see cref="Write"/>.</summary>
    /// <param name="json">UTF-8 JSON, or <c>null</c>.</param>
    /// <returns>The message, or <c>null</c> when the bytes are not a valid one.</returns>
    public static BackplaneMessage? Read(byte[]? json)
    {
        try
        {
            Wire? wire = json is null ? null : JsonSerializer.Deserialize(json, WireContext.Default.Wire);
            return wire is null || wire.Snapshot?.Connections.Any(connection => connection is null) == true
                ? null
                : new BackplaneMessage(
                    wire.Kind, wire.InstanceId, wire.Sequence, (object?)wire.Delta ?? (object?)wire.Snapshot ?? wire.SyncRequest);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal sealed record Wire(
        string Kind,
        string InstanceId,
        long Sequence,
        DeltaPayload? Delta = null,
        SnapshotPayload? Snapshot = null,
        SyncRequestPayload? SyncRequest = null);

    [JsonSourceGenerationOptions(RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
    [JsonSerializable(typeof(Wire))]
    internal sealed partial class WireContext : JsonSerializerContext;
}

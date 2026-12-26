using System.Text;
using Xunit;

namespace Trysac.SignalrPresenceHub.Tests;

public sealed class BackplaneJsonTests
{
    [Fact]
    public void EveryKindOfMessageSurvivesTheTrip()
    {
        BackplaneMessage[] messages =
        [
            new("heartbeat", "a", 7),
            new("delta", "a", 1, new DeltaPayload("connect", "c1", "ana", "")),
            new("sync_request", "a", 0, new SyncRequestPayload(null)),
            new("sync_request", "a", 0, new SyncRequestPayload("b")),
        ];

        Assert.All(messages, message => Assert.Equal(message, BackplaneJson.Read(BackplaneJson.Write(message))));
    }

    [Fact]
    public void ASnapshotKeepsItsConnectionsAndRooms()
    {
        var sent = new BackplaneMessage("snapshot", "a", 3, new SnapshotPayload([new("c1", "ana", ["lobby", "staff"])]));

        BackplaneMessage? read = BackplaneJson.Read(BackplaneJson.Write(sent));

        ConnectionSnapshot connection = Assert.Single(Assert.IsType<SnapshotPayload>(read?.Payload).Connections);
        Assert.Equal(("c1", "ana"), (connection.ConnectionId, connection.UserId));
        Assert.Equal(["lobby", "staff"], connection.Rooms);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"Kind\":null,\"InstanceId\":\"a\",\"Sequence\":1}")]
    [InlineData("{\"Kind\":\"snapshot\",\"InstanceId\":\"a\",\"Sequence\":1,\"Snapshot\":{\"Connections\":[null]}}")]
    [InlineData("{\"Kind\":\"snapshot\",\"InstanceId\":\"a\",\"Sequence\":1,\"Snapshot\":{\"Connections\":[{\"ConnectionId\":\"c\",\"UserId\":\"u\"}]}}")]
    public void WhatIsNotAMessageIsIgnored(string json) => Assert.Null(BackplaneJson.Read(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void NothingIsNotAMessage() => Assert.Null(BackplaneJson.Read(null));
}

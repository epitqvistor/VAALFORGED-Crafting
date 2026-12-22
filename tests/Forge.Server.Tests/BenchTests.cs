using System.Collections.Concurrent;
using GameServer.Core.Protocol.Instance;
using Vaalytics.Mods.Forge.Client;

namespace Forge.Server.Tests;

public class BenchTests
{
    readonly List<string> _log = [];
    const uint Bench = 40, Hash = 2794751436;

    static Player AtBench(uint hash = Hash)
    {
        var player = new Player(new(1, "Hideout", 100, 100, 10, 10, null, []), 1, 1) { BenchOpen = true, CraftingBenchObject = Bench };
        player.HideoutDoodads[Bench] = new HideoutCatalog.Doodad("Bench", hash, HideoutCatalog.CraftingBenchType, null, 10, 10, 0, 0);
        return player;
    }

    /// <summary>A C→S 0x02CA ruleset action of the host ruleset, with a payload under 128 bytes.</summary>
    static byte[] Action(byte[] frame) =>
        [InstanceRulesets.ActionId >> 8, InstanceRulesets.ActionId & 0xFF, NmodEnvelope.HostRulesetId, (byte)frame.Length, .. frame];

    /// <summary>The client covers the bench when it sees this message of LocalExile's.</summary>
    [Fact]
    public void TheClientKnows_TheMessageThatOpensTheBench()
    {
        byte[] open = InstanceWaypoints.OpenUi(InstanceWaypoints.CraftingBenchUi);
        Assert.True(BenchCover.Opens((ushort)(open[0] << 8 | open[1]), open.AsSpan(2)));
        Assert.False(BenchCover.Opens((ushort)(open[0] << 8 | open[1]), InstanceWaypoints.OpenUi(0).AsSpan(2)));
    }

    [Fact]
    public void Active_AtTheForgesOpenBench() => Assert.True(BenchWatch.Active(AtBench(), Hash));

    [Fact]
    public void Active_NotWhenClosedAnotherOrRemoved()
    {
        Assert.False(BenchWatch.Active(AtBench(hash: 7), Hash));

        Player closed = AtBench();
        closed.BenchOpen = false;
        Assert.False(BenchWatch.Active(closed, Hash));

        Player town = AtBench();
        town.CraftingBenchObject = 0;
        Assert.False(BenchWatch.Active(town, Hash));

        Player removed = AtBench();
        removed.HideoutDoodads.Remove(Bench);
        Assert.False(BenchWatch.Active(removed, Hash));
    }

    [Fact]
    public async Task Bridge_NeverConsumesTheHandshake()
    {
        var bridge = new ForgeBridge((_, _, _) => throw new InvalidOperationException("Not a message of this channel."), (_, line) => _log.Add(line));
        byte[] handshake = Action(NmodEnvelope.Encode("__host", "ClientHandshake", "{}", 1));
        Assert.False(await bridge.HandleAsync(AtBench(), handshake));

        // With another mod's gateway bus this bridge does not answer, and still leaves the packet to the others.
        const string bus = "LocalExile.NativeMods.GatewayBus.v1";
        var participants = new ConcurrentDictionary<string, object[]> { ["other"] = [] };
        AppDomain.CurrentDomain.SetData(bus, new ConcurrentDictionary<string, object> { ["participants"] = participants });
        try { Assert.False(await bridge.HandleAsync(AtBench(), handshake)); }
        finally { AppDomain.CurrentDomain.SetData(bus, null); }
    }

    [Fact]
    public async Task Bridge_SaysWhenNothingWasSent()
    {
        var bridge = new ForgeBridge((_, _, _) => Task.CompletedTask, (_, line) => _log.Add(line));
        Player player = AtBench();
        player.LeavingArea = true;
        Assert.False(await bridge.SendAsync(player, new CloseForge(1)));
        Assert.StartsWith("CloseForge was not sent: ", _log[^1]);
    }

    [Fact]
    public async Task Bridge_ConsumesOnlyItsOwnChannel()
    {
        List<(string, string)> received = [];
        var bridge = new ForgeBridge((_, type, json) => { received.Add((type, json)); return Task.CompletedTask; }, (_, line) => _log.Add(line));
        Player player = AtBench();
        byte[] own = Action(NmodEnvelope.Encode(ForgeProtocol.Channel, "BenchOpened", "{}", 1));
        Assert.True(await bridge.HandleAsync(player, own));
        Assert.False(await bridge.HandleAsync(player, Action(NmodEnvelope.Encode("smartatlas", "BenchOpened", "{}", 1))));
        Assert.Empty(_log);
        Assert.False(await bridge.HandleAsync(player, Action([1, 2, 3])));
        Assert.Equal("a LECE message of 3 bytes got no answer: its envelope cannot be read.", Assert.Single(_log));
        Assert.False(await bridge.HandleAsync(player, own[..^1]));
        Assert.False(await bridge.HandleAsync(player, []));
        Assert.Equal([("BenchOpened", "{}")], received);
    }
}

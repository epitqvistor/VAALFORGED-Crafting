using System.Buffers;
using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using GameServer.Core.Protocol.Instance;

namespace Vaalytics.Mods.Forge;

/// <summary>
/// The server end of the LECE HostRuleset (0xA0) channel <see cref="ForgeProtocol.Channel"/> (C→S 0x02CA in, S→C 0x02C9
/// out). Handshake handling follows the official LocalExile-Mods bridges (siphon-orb NativeBridgeProtocol, Apache-2.0):
/// the <c>ClientHandshake</c> is answered unless a GatewayBridgeBus is present, and never consumed, so every mod sees it.
/// </summary>
/// <param name="log">For lines that a client can cause: they are limited for each player.</param>
internal sealed class ForgeBridge(Func<Player, string, string, Task> onMessage, Action<Player, string> log)
{
    const string SystemChannel = "__host";
    const string ClientHandshakeType = "ClientHandshake";
    const string ServerHandshakeType = "ServerHandshake";
    const string GatewayBusDomainKey = "LocalExile.NativeMods.GatewayBus.v1";

    long _sequence;

    /// <summary>True when the packet was a message of this channel.</summary>
    public async Task<bool> HandleAsync(Player player, byte[] message)
    {
        byte row;
        byte[] payload;
        try { (row, payload) = InstanceRulesets.ReadAction(message); }
        catch (InvalidDataException) { return false; }
        if (row != NmodEnvelope.HostRulesetId) return false;
        if (!NmodEnvelope.TryDecode(payload, out string channel, out string type, out string json))
        {
            // It may have been meant for any mod, so the others still see it.
            log(player, $"a LECE message of {payload.Length} bytes got no answer: its envelope cannot be read.");
            return false;
        }

        if (channel == SystemChannel && type == ClientHandshakeType)
        {
            if (!HasExternalGatewayBus())
                await SendAsync(player, SystemChannel, ServerHandshakeType, ServerHandshakeJson()).ConfigureAwait(false);
            return false;
        }
        if (!string.Equals(channel, ForgeProtocol.Channel, StringComparison.OrdinalIgnoreCase)) return false;
        await onMessage(player, type, json).ConfigureAwait(false);
        return true;
    }

    /// <summary>False when nothing was sent: the player is leaving or gone, or the sending failed (logged).</summary>
    public Task<bool> SendAsync<T>(Player player, T message) =>
        SendAsync(player, ForgeProtocol.Channel, typeof(T).Name, ForgeJson.Write(message));

    async Task<bool> SendAsync(Player player, string channel, string type, string json)
    {
        IClientChannel client = Client.For(player);
        if (!client.Connected || player.LeavingArea)
        {
            log(player, $"{type} was not sent: the {(client.Connected ? "player is leaving the area" : "client is not connected")}.");
            return false;
        }
        byte[] frame = NmodEnvelope.Encode(channel, type, json, Interlocked.Increment(ref _sequence));
        try
        {
            await client.SendRuleset(NmodEnvelope.HostRulesetId, frame, $"0x02c9 {ForgeProtocol.Channel} {type}").ConfigureAwait(false);
            return true;
        }
        catch (Exception ex)
        {
            log(player, $"sending {type} ({frame.Length} bytes) failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    static bool HasExternalGatewayBus() =>
        AppDomain.CurrentDomain.GetData(GatewayBusDomainKey) is ConcurrentDictionary<string, object> state
        && state.TryGetValue("participants", out object? raw)
        && raw is ConcurrentDictionary<string, object[]> { IsEmpty: false };

    static string ServerHandshakeJson()
    {
        var buffer = new ArrayBufferWriter<byte>(256);
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("serverVersion", "LocalExile-3.29.3d");
            w.WriteString("bridgeVersion", "1.2.3");
            w.WriteNumber("protocolVersion", NmodEnvelope.ProtocolVersion);
            w.WriteNumber("hostRulesetId", NmodEnvelope.HostRulesetId);
            w.WriteNumber("preferredTransport", 1);
            w.WriteStartArray("requiredMods");
            w.WriteEndArray();
            w.WriteStartArray("serverCapabilities");
            w.WriteStringValue(ForgeProtocol.Channel);
            w.WriteEndArray();
            w.WriteNull("expectedContentRowMapDigest");
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }
}

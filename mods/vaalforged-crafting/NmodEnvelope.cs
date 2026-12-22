using System.Buffers.Binary;
using System.Text;

namespace Vaalytics.Mods.Forge;

/// <summary>
/// The LECE <c>HostRuleset</c> (0xA0) "NMOD" envelope: magic u32 BE, protocol version u16 BE, channel (u16 length +
/// UTF-8), message type (u16 length + UTF-8), JSON payload (u32 length + UTF-8), sequence i64 BE. Same layout as the
/// official LocalExile-Mods server bridges (siphon-orb NativeBridgeProtocol, Apache-2.0).
/// </summary>
public static class NmodEnvelope
{
    public const byte HostRulesetId = 0xA0;
    public const uint Magic = 0x4E4D4F44; // "NMOD"
    public const ushort ProtocolVersion = 1;

    public static byte[] Encode(string channel, string messageType, string payloadJson, long sequence)
    {
        byte[] c = Encoding.UTF8.GetBytes(channel);
        byte[] t = Encoding.UTF8.GetBytes(messageType);
        byte[] p = Encoding.UTF8.GetBytes(payloadJson);
        byte[] buffer = new byte[4 + 2 + 2 + c.Length + 2 + t.Length + 4 + p.Length + 8];
        Span<byte> s = buffer;
        int o = 0;
        BinaryPrimitives.WriteUInt32BigEndian(s[o..], Magic); o += 4;
        BinaryPrimitives.WriteUInt16BigEndian(s[o..], ProtocolVersion); o += 2;
        BinaryPrimitives.WriteUInt16BigEndian(s[o..], (ushort)c.Length); o += 2;
        c.CopyTo(s[o..]); o += c.Length;
        BinaryPrimitives.WriteUInt16BigEndian(s[o..], (ushort)t.Length); o += 2;
        t.CopyTo(s[o..]); o += t.Length;
        BinaryPrimitives.WriteUInt32BigEndian(s[o..], (uint)p.Length); o += 4;
        p.CopyTo(s[o..]); o += p.Length;
        BinaryPrimitives.WriteInt64BigEndian(s[o..], sequence);
        return buffer;
    }

    public static bool TryDecode(ReadOnlySpan<byte> frame, out string channel, out string messageType, out string payloadJson)
    {
        channel = messageType = payloadJson = string.Empty;
        if (frame.Length < 22 || BinaryPrimitives.ReadUInt32BigEndian(frame) != Magic
            || BinaryPrimitives.ReadUInt16BigEndian(frame[4..]) != ProtocolVersion) return false;
        int o = 6;
        int cLen = BinaryPrimitives.ReadUInt16BigEndian(frame[o..]); o += 2;
        if (o + cLen + 2 > frame.Length) return false;
        string c = Encoding.UTF8.GetString(frame.Slice(o, cLen)); o += cLen;
        int tLen = BinaryPrimitives.ReadUInt16BigEndian(frame[o..]); o += 2;
        if (o + tLen + 4 > frame.Length) return false;
        string t = Encoding.UTF8.GetString(frame.Slice(o, tLen)); o += tLen;
        uint pLen = BinaryPrimitives.ReadUInt32BigEndian(frame[o..]); o += 4;
        if (o + (long)pLen + 8 > frame.Length) return false;
        payloadJson = Encoding.UTF8.GetString(frame.Slice(o, (int)pLen));
        channel = c;
        messageType = t;
        return true;
    }
}

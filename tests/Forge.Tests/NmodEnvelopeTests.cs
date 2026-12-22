using System.Buffers.Binary;

namespace Forge.Tests;

public class NmodEnvelopeTests
{
    static byte[] Frame() => NmodEnvelope.Encode("c", "t", "{}", 7);

    static void AssertRefused(ReadOnlySpan<byte> frame)
    {
        Assert.False(NmodEnvelope.TryDecode(frame, out string channel, out string type, out string payload));
        Assert.Equal(("", "", ""), (channel, type, payload));
    }

    [Fact]
    public void Truncated_AtEveryLength_ReturnsFalse()
    {
        byte[] frame = Frame();
        for (int length = 0; length < frame.Length; length++) AssertRefused(frame.AsSpan(0, length));
    }

    [Fact]
    public void BadMagic_ReturnsFalse()
    {
        byte[] frame = Frame();
        frame[0] ^= 1;
        AssertRefused(frame);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(NmodEnvelope.ProtocolVersion + 1)]
    public void WrongVersion_ReturnsFalse(int version)
    {
        byte[] frame = Frame();
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4), (ushort)version);
        AssertRefused(frame);
    }

    // The offsets of the channel, type and payload lengths in Frame(), whose channel and type are one byte each.
    [Theory]
    [InlineData(6, 2)]
    [InlineData(9, 2)]
    [InlineData(12, 4)]
    public void OversizedLength_ReturnsFalse(int offset, int width)
    {
        byte[] frame = Frame();
        frame.AsSpan(offset, width).Fill(0xFF);
        AssertRefused(frame);
    }
}

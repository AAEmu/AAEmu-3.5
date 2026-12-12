#nullable enable

using AAEmu.Commons.Network;

namespace AAEmu.UnitTests.Commons.Network;

public class PacketTraceTests
{
    [Test]
    public async Task HeaderAndChunksRoundTrip()
    {
        using var stream = new MemoryStream();
        PacketTrace.WriteHeader(stream);
        byte[] first = [0x04, 0x00, 0x2A, 0x00, 0x01, 0x02];
        byte[] second = [0x02, 0x00, 0x31];
        PacketTrace.WriteChunk(stream, PacketTraceDirection.ClientToServer, first, first.Length);
        PacketTrace.WriteChunk(stream, PacketTraceDirection.ServerToClient, second, second.Length);
        stream.Position = 0;

        await Assert.That(PacketTrace.TryReadHeader(stream)).IsTrue();
        var one = PacketTrace.ReadChunk(stream);
        var two = PacketTrace.ReadChunk(stream);

        await Assert.That(one).IsNotNull();
        await Assert.That(one!.Direction).IsEqualTo(PacketTraceDirection.ClientToServer);
        await Assert.That(one.Bytes).IsEquivalentTo(first);
        await Assert.That(two!.Direction).IsEqualTo(PacketTraceDirection.ServerToClient);
        await Assert.That(two.Bytes).IsEquivalentTo(second);
        await Assert.That(PacketTrace.ReadChunk(stream)).IsNull();
    }

    [Test]
    public async Task FrameOpCodes_SlicesEveryCompleteFrame()
    {
        byte[] chunk = [0x04, 0x00, 0x2A, 0x00, 0x01, 0x02, 0x02, 0x00, 0x31, 0x00];

        var opCodes = PacketTrace.FrameOpCodes(chunk, chunk.Length).ToArray();

        await Assert.That(opCodes).IsEquivalentTo([(ushort)0x2A, (ushort)0x31]);
    }

    [Test]
    public async Task FrameOpCodes_StopsOnTruncatedTail()
    {
        byte[] chunk = [0x08, 0x00, 0x2A, 0x00];

        var opCodes = PacketTrace.FrameOpCodes(chunk, chunk.Length).ToArray();

        await Assert.That(opCodes.Length).IsEqualTo(0);
    }
}

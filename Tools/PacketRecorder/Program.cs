#nullable enable

using System.Net;
using System.Net.Sockets;

using AAEmu.Commons.Network;

namespace AAEmu.PacketRecorder;

/// <summary>
/// Локальный TCP-прокси, который пишет трафик клиент↔сервер в AARC1.
/// Пример: AAEmu.PacketRecorder --listen 127.0.0.1:12400 --target 127.0.0.1:1239 --output trace.aarc1
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--summary")
            return Summarize(args[1]);

        if (!TryParse(args, out var listen, out var target, out var output))
        {
            Console.Error.WriteLine("Usage: --listen host:port --target host:port --output file.aarc1");
            return 1;
        }

#pragma warning disable CA2000 // TcpListener is stopped in the finally block below; it has no Dispose on this target.
        var listener = new TcpListener(listen!);
#pragma warning restore CA2000
        listener.Start();
        Console.WriteLine($"Recording {listen} -> {target} into {output}");
        using var client = await listener.AcceptTcpClientAsync();
        using var server = new TcpClient();
        await server.ConnectAsync(target!);

        using var file = File.Create(output!);
        PacketTrace.WriteHeader(file);

        var clientStream = client.GetStream();
        var serverStream = server.GetStream();
        using var cts = new CancellationTokenSource();
        var forward = Pump(clientStream, serverStream, PacketTraceDirection.ClientToServer, file, cts.Token);
        var backward = Pump(serverStream, clientStream, PacketTraceDirection.ServerToClient, file, cts.Token);

        try
        {
            await Task.WhenAny(forward, backward);
            cts.Cancel();
            await Task.WhenAll(forward, backward);
        }
        finally
        {
            listener.Stop();
        }

        Console.WriteLine("Trace complete.");
        return 0;
    }

    private static async Task Pump(NetworkStream input, NetworkStream output, PacketTraceDirection direction,
        Stream trace, CancellationToken cancellationToken)
    {
        var buffer = new byte[64 * 1024];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var read = await input.ReadAsync(buffer, cancellationToken);
                if (read == 0)
                    return;
                lock (trace)
                    PacketTrace.WriteChunk(trace, direction, buffer, read);
                await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when the other direction finishes.
        }
        finally
        {
            output.Close();
        }
    }

    private static int Summarize(string path)
    {
        if (!File.Exists(path))
        {
            Console.Error.WriteLine($"Trace not found: {path}");
            return 1;
        }

        using var stream = File.OpenRead(path);
        if (!PacketTrace.TryReadHeader(stream))
        {
            Console.Error.WriteLine("Not an AARC1 trace.");
            return 1;
        }

        var counts = new Dictionary<PacketTraceDirection, Dictionary<ushort, int>>();
        var chunks = 0;
        while (PacketTrace.ReadChunk(stream) is { } chunk)
        {
            chunks++;
            if (!counts.TryGetValue(chunk.Direction, out var perDirection))
                counts[chunk.Direction] = perDirection = [];
            foreach (var opcode in PacketTrace.FrameOpCodes(chunk.Bytes, chunk.Bytes.Length))
                perDirection[opcode] = perDirection.GetValueOrDefault(opcode) + 1;
        }

        Console.WriteLine($"AARC1: {chunks} chunks");
        foreach (var (direction, perDirection) in counts)
        {
            Console.WriteLine($"{direction}: {perDirection.Count} distinct opcodes");
            foreach (var (opcode, count) in perDirection.OrderByDescending(e => e.Value).Take(20))
                Console.WriteLine($"  0x{opcode:X4}: {count}");
        }
        return 0;
    }

    private static bool TryParse(string[] args, out IPEndPoint? listen, out IPEndPoint? target, out string? output)
    {
        listen = target = null;
        output = null;
        for (var i = 0; i + 1 < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--listen":
                    listen = ParseEndPoint(args[i + 1]);
                    break;
                case "--target":
                    target = ParseEndPoint(args[i + 1]);
                    break;
                case "--output":
                    output = args[i + 1];
                    break;
            }
        }
        return listen != null && target != null && !string.IsNullOrEmpty(output);
    }

    private static IPEndPoint? ParseEndPoint(string value)
    {
        var parts = value.Split(':');
        if (parts.Length != 2 || !IPAddress.TryParse(parts[0], out var address) ||
            !int.TryParse(parts[1], out var port))
            return null;
        return new IPEndPoint(address, port);
    }
}

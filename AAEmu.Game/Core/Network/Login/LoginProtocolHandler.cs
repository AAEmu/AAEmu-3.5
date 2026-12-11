#nullable enable

using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using AAEmu.Commons.Network;
using AAEmu.Commons.Network.Core;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Connections;
using AAEmu.Game.Models.Tasks.ServerLoad;
using NLog;

namespace AAEmu.Game.Core.Network.Login;

public class LoginProtocolHandler : BaseProtocolHandler
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    private readonly ConcurrentDictionary<uint, Type> _packets = new();
    private PacketStream _lastPacket;
    private LoadTask _loadTask;

    public override void OnConnect(ISession session)
    {
        Logger.Info("Connect to {0} established, session id: {1}", session.Ip.ToString(), session.SessionId.ToString(CultureInfo.InvariantCulture));
        var con = new LoginConnection(session);
        con.OnConnect();
        LoginNetwork.Instance.SetConnection(con);

        _loadTask = new LoadTask();
        TaskManager.Instance.Schedule(_loadTask, null, TimeSpan.FromMinutes(1));
    }

    public override void OnDisconnect(ISession session)
    {
        Logger.Info("Connection to LoginServer has been lost");
        LoginNetwork.Instance.SetConnection(null);
        session.Close();
        if (_loadTask != null)
        {
            TaskManager.Instance.Cancel(_loadTask);
            _loadTask = null;
        }

        // TODO Hard Restart
        LoginNetwork.Instance.Stop();
        LoginNetwork.Instance.Start();
    }

    public override void OnReceive(ISession session, byte[] buf, int offset, int bytes)
    {
        var stream = new PacketStream();
        var connection = LoginNetwork.Instance.GetConnection();
        if (_lastPacket != null)
        {
            stream.Insert(0, _lastPacket);
            _lastPacket = null;
        }
        stream.Insert(stream.Count, buf, offset, bytes);
        PacketStream? pending = stream;
        while (pending is { Count: > 0 })
        {
            switch (LengthPrefixedFrames.TryTake(ref pending, LengthPrefixedFrames.MinOpcodePayloadBytes, out var frame))
            {
                case LengthPrefixedFrameResult.NeedMore:
                    connection.LastPacket = pending;
                    return;
                case LengthPrefixedFrameResult.DroppedInvalidLength:
                    Logger.Warn("Dropped invalid login frame from {0}", session.Ip);
                    continue;
                case LengthPrefixedFrameResult.GotFrame:
                    frame!.ReadUInt16(); // len
                    var type = frame.ReadUInt16();
                    _packets.TryGetValue(type, out var classType);
                    if (classType == null)
                    {
                        HandleUnknownPacket(connection, type, frame);
                    }
                    else
                    {
                        var packet = (LoginPacket)Activator.CreateInstance(classType);
                        packet.Connection = connection;
                        packet.Decode(frame);
                    }
                    break;
            }
        }
    }

    public void RegisterPacket(uint type, Type classType)
    {
        if (_packets.ContainsKey(type))
            _packets.TryRemove(type, out _);

        _packets.TryAdd(type, classType);
    }

    private static void HandleUnknownPacket(LoginConnection connection, uint type, PacketStream stream)
    {
        var dump = new StringBuilder();
        for (var i = stream.Pos; i < stream.Count; i++)
            dump.AppendFormat("{0:x2} ", stream.Buffer[i]);
        Logger.Error("Unknown packet 0x{0:x2} from {1}:\n{2}", type, connection.Ip, dump);
    }
}

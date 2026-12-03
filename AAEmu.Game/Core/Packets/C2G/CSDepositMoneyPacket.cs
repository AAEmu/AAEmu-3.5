using AAEmu.Commons.Network;
using AAEmu.Game.Core.Network.Game;

namespace AAEmu.Game.Core.Packets.C2G;

public class CSDepositMoneyPacket() : GamePacket(CSOffsets.CSDepositMoneyPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var amount = stream.ReadInt32();
        var aapoint = stream.ReadInt32();

        Logger.Debug("DepositMoney: amount -> {0}, aa_point -> {1}", amount, aapoint);

        Connection.ActiveChar.TransferBankMoney(amount, deposit: true);
    }
}

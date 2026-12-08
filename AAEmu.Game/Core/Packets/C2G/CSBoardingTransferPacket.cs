using AAEmu.Commons.Network;
using AAEmu.Game.Core.Managers;
using AAEmu.Game.Core.Network.Game;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.DoodadObj.Static;
using AAEmu.Game.Models.Game.Units;

namespace AAEmu.Game.Core.Packets.C2G;

/// <summary>
/// Public transport boarding: <c>ap</c> 2..7 is a passenger seat, <c>ap = 0</c> is the client's
/// unboard request. The motor and its boarding part share <c>tl</c>; the seat is looked up on the
/// unit whose model authors that attach point.
/// </summary>
public class CSBoardingTransferPacket() : GamePacket(CSOffsets.CSBoardingTransferPacket, 5)
{
    public override void Read(PacketStream stream)
    {
        var tl = stream.ReadUInt16();
        var ap = stream.ReadByte();

        Logger.Warn("BoardingTransfer, Tl: {0}, Ap: {1}", tl, ap);

        var character = Connection.ActiveChar;
        var transfers = character?.ParentWorld?.TransferManager.GetTransfers();
        if (character == null || transfers == null)
            return;

        if (TransferBoardingRules.IsUnboard(ap))
        {
            Unboard(character, transfers);
            return;
        }

        Board(character, transfers, tl, ap);
    }

    private static void Board(Character character, Transfer[] transfers, ushort tl, byte ap)
    {
        if (!TransferBoardingRules.IsPassengerSeat(ap))
        {
            character.SendErrorMessage(ErrorMessageType.SlaveCannotBind);
            return;
        }

        var transfer = transfers.FirstOrDefault(t => t.TlId == tl && HasSeat(t, ap));
        var dead = character.IsDead;
        var seatedElsewhere = character.AttachedPoint != AttachPointKind.None || character.Bonding != null;
        var onTransfer = transfers.Any(t => t.AttachedCharacters.Contains(character));
        var distance = transfer == null ? float.MaxValue : character.GetDistanceTo(transfer);

        if (!TransferBoardingRules.CanBoard(dead, seatedElsewhere, onTransfer, transfer != null,
                distance, TransferBoardingRules.FallbackRange))
        {
            character.SendErrorMessage(
                dead ? ErrorMessageType.SlaveCannotBindWhileIsDead
                : seatedElsewhere || onTransfer ? ErrorMessageType.SlaveUnbindFirst
                : transfer == null ? ErrorMessageType.SlaveCannotBind
                : ErrorMessageType.TooFarAway);
            return;
        }

        transfer.AttachedCharacters.Add(character);
        character.AttachedPoint = (AttachPointKind)ap;
        character.Transform.Parent = transfer.Transform;
        character.Transform.StickyParent = transfer.Transform;
        character.BroadcastPacket(
            new SCUnitAttachedPacket(character.ObjId, character.AttachedPoint, AttachUnitReason.BoardTransfer, transfer.ObjId),
            true);
    }

    private static bool HasSeat(Transfer transfer, byte attachPoint)
    {
        var subType = ModelManager.Instance.GetModelType(transfer.ModelId)?.SubType ?? "VehicleModel";
        return ModelManager.Instance.ModelHasAttachPoint(subType, transfer.ModelId, attachPoint);
    }

    private static void Unboard(Character character, Transfer[] transfers)
    {
        var detached = false;
        foreach (var transfer in transfers)
        {
            if (transfer.AttachedCharacters.Remove(character))
                detached = true;
        }

        if (!detached && character.AttachedPoint == AttachPointKind.None)
            return;

        character.AttachedPoint = AttachPointKind.None;
        character.Transform.Parent = null;
        character.Transform.StickyParent = null;
        character.BroadcastPacket(new SCUnitDetachedPacket(character.ObjId, AttachUnitReason.BoardTransfer), true);
    }
}

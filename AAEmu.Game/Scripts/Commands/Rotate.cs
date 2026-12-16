using AAEmu.Game.Core.Managers;
using AAEmu.Game.Models.Game.Units.Movements;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Utils;
using AAEmu.Game.Models.Game.Models;
using AAEmu.Game.Utils.Scripts;

namespace AAEmu.Game.Scripts.Commands;

public class Rotate : ICommand
{
    public string[] CommandNames { get; set; } = ["rotate", "lookatme", "face"];

    public void OnLoad()
    {
        CommandManager.Instance.Register(CommandNames, this);
    }

    public string GetCommandLineHelp()
    {
        return "[angle]";
    }

    public string GetCommandHelpText()
    {
        return "Rotate target unit towards you, or set it's local rotation to a given angle";
    }

    public void Execute(Character character, string[] args, IMessageOutput messageOutput)
    {
        // /face me - rotate the character itself to face its current target.
        if (args.Length > 0 && args[0].Equals("me", System.StringComparison.OrdinalIgnoreCase))
        {
            if (character.CurrentTarget == null)
            {
                CommandManager.SendErrorText(this, messageOutput, "You need to target a unit first");
                return;
            }

            var target = character.CurrentTarget;
            var angle = (float)MathUtil.CalculateAngleFrom(
                character.Transform.World.Position, target.Transform.World.Position) - 90f;
            character.Transform.Local.SetRotationDegree(0f, 0f, angle);

            var moveType = (UnitMoveType)MoveType.GetType(MoveTypeEnum.Unit);
            moveType.X = character.Transform.World.Position.X;
            moveType.Y = character.Transform.World.Position.Y;
            moveType.Z = character.Transform.World.Position.Z;
            moveType.RotationX = MathUtil.ConvertRadianToDirection(character.Transform.Local.Rotation.X);
            moveType.RotationY = MathUtil.ConvertRadianToDirection(character.Transform.Local.Rotation.Y);
            moveType.RotationZ = MathUtil.ConvertRadianToDirection(character.Transform.Local.Rotation.Z);
            moveType.ActorFlags = 5;
            moveType.DeltaMovement = new sbyte[3];
            moveType.Stance = GameStanceType.Relaxed;
            moveType.Alertness = MoveTypeAlertness.Idle;
            moveType.Time += 50;
            character.BroadcastPacket(new SCOneUnitMovementPacket(character.ObjId, moveType), true);
            CommandManager.SendNormalText(this, messageOutput,
                $"Facing {target.ObjId}, rotation {angle:0.#} deg ({character.Transform.Local.Rotation.Z:0.00} rad)");
            return;
        }

        if (character.CurrentTarget != null)
        {
            character.SendMessage(
                $"[Rotate] Unit: {character.CurrentTarget.Name}, ObjId: {character.CurrentTarget.ObjId}");

            // var Seq = (uint)Rand.Next(0, 10000);
            var moveType = (UnitMoveType)MoveType.GetType(MoveTypeEnum.Unit);

            moveType.X = character.CurrentTarget.Transform.World.Position.X;
            moveType.Y = character.CurrentTarget.Transform.World.Position.Y;
            moveType.Z = character.CurrentTarget.Transform.World.Position.Z;

            var angle = (float)MathUtil.CalculateAngleFrom(character.CurrentTarget.Transform.World.Position,
                character.Transform.World.Position) - 90f;
            var rotZ = MathUtil.ConvertDegreeToSByteDirection(angle);

            character.CurrentTarget.Transform.Local.SetRotationDegree(0f, 0f, angle);
            // character.CurrentTarget.Transform.Local.LookAt(character.Transform.Local.Position);

            moveType.RotationX = MathUtil.ConvertRadianToDirection(character.CurrentTarget.Transform.Local.Rotation.X);
            moveType.RotationY = MathUtil.ConvertRadianToDirection(character.CurrentTarget.Transform.Local.Rotation.Y);
            moveType.RotationZ = MathUtil.ConvertRadianToDirection(character.CurrentTarget.Transform.Local.Rotation.Z);
            // moveType.RotationZ = rotZ;

            moveType.ActorFlags = 5;
            moveType.DeltaMovement = new sbyte[3];
            moveType.DeltaMovement[0] = 0;
            moveType.DeltaMovement[1] = 0;
            moveType.DeltaMovement[2] = 0;
            moveType.Stance = GameStanceType.Relaxed; // 1; //combat=0, idle=1
            moveType.Alertness = MoveTypeAlertness.Idle; //idle=0, combat=2
            moveType.Time += 50; // has to change all the time for normal motion.

            character.BroadcastPacket(new SCOneUnitMovementPacket(character.CurrentTarget.ObjId, moveType), true);
            CommandManager.SendNormalText(this, messageOutput,
                $"New rotation {angle}° ({character.CurrentTarget.Transform.Local.Rotation.Z:0.00} rad, sbyte {rotZ}) for {character.CurrentTarget.ObjId}");
            CommandManager.SendNormalText(this, messageOutput,
                $"New position {character.CurrentTarget.Transform.Local}");
        }
        else
        {
            CommandManager.SendErrorText(this, messageOutput, "You need to target a unit first");
        }
    }
}

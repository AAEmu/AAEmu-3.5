using System.Numerics;
using AAEmu.Commons.Network;
using AAEmu.Commons.Utils;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.StaticValues;
using MySql.Data.MySqlClient;

namespace AAEmu.Game.Models.Game.Expeditions;

public class ExpeditionMember : PacketMarshaler
{
    public FactionsEnum ExpeditionId { get; set; }
    public uint CharacterId { get; set; }
    public bool InParty { get; set; }
    public bool IsOnline { get; set; }
    public DateTime LastWorldLeaveTime { get; set; }
    public string Name { get; set; }
    public byte Level { get; set; }
    public byte HeirLevel { get; set; }
    public uint ZoneId { get; set; }
    public uint Id3 { get; set; } // TODO mb system faction.Id?
    public byte[] Abilities { get; set; } = [11, 11, 11];
    public byte Role { get; set; }
    public Vector3 Position { get; set; } = Vector3.Zero;
    public string Memo { get; set; }
    public DateTime TransferRequestedTime { get; set; }
    public DateTime NationJoinTime { get; set; }
    public int ContributionPoint { get; set; }
    public int GearScore { get; set; }

    public void Refresh(Character character)
    {
        IsOnline = true;
        Position = character.Transform.World.Position;
        ZoneId = character.Transform.ZoneId;
        Abilities = [(byte)character.Ability1, (byte)character.Ability2, (byte)character.Ability3];
        Level = character.Level;
        HeirLevel = character.HeirLevel;
        Name = character.Name;
        LastWorldLeaveTime = DateTime.UtcNow;
    }

    public void Save(MySqlConnection connection, MySqlTransaction transaction)
    {
        using (var command = connection.CreateCommand())
        {
            command.Connection = connection;
            command.Transaction = transaction;

            command.CommandText = """
                INSERT INTO expedition_members(character_id, expedition_id, name, level, role, last_leave_time, ability1, ability2, ability3, memo)
                VALUES (@character_id, @expedition_id, @name, @level, @role, @last_leave_time, @ability1, @ability2, @ability3, @memo)
                ON DUPLICATE KEY UPDATE
                    contribution_point = IF(expedition_id = @expedition_id, contribution_point, 0),
                    expedition_id = @expedition_id, name = @name, level = @level, role = @role, last_leave_time = @last_leave_time,
                    ability1 = @ability1, ability2 = @ability2, ability3 = @ability3, memo = @memo
                """;
            command.Parameters.AddWithValue("@character_id", this.CharacterId);
            command.Parameters.AddWithValue("@expedition_id", this.ExpeditionId);
            command.Parameters.AddWithValue("@name", this.Name);
            command.Parameters.AddWithValue("@level", this.Level);
            command.Parameters.AddWithValue("@role", this.Role);
            command.Parameters.AddWithValue("@last_leave_time", this.LastWorldLeaveTime);
            command.Parameters.AddWithValue("@ability1", this.Abilities[0]);
            command.Parameters.AddWithValue("@ability2", this.Abilities[1]);
            command.Parameters.AddWithValue("@ability3", this.Abilities[2]);
            command.Parameters.AddWithValue("@memo", this.Memo);
            command.ExecuteNonQuery();
        }
    }

    internal void SaveContributionPoint(MySqlConnection connection, MySqlTransaction transaction, int points)
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE expedition_members SET contribution_point = @points
            WHERE character_id = @character_id AND expedition_id = @expedition_id AND contribution_point < @points
            """;
        command.Parameters.AddWithValue("@points", points);
        command.Parameters.AddWithValue("@character_id", CharacterId);
        command.Parameters.AddWithValue("@expedition_id", (uint)ExpeditionId);
        command.ExecuteNonQuery();
    }

    public override PacketStream Write(PacketStream stream)
    {
        stream.Write((uint)ExpeditionId);
        stream.Write(CharacterId);
        stream.Write(InParty);
        stream.Write(IsOnline);
        stream.Write(LastWorldLeaveTime);
        stream.Write(Name);
        stream.Write(Level);
        stream.Write(HeirLevel);
        stream.Write(ZoneId);
        stream.Write(Id3);
        foreach (var ability in Abilities)
            stream.Write(ability);
        stream.Write(Role);
        stream.Write(Helpers.ConvertLongX(Position.X));
        stream.Write(Helpers.ConvertLongY(Position.Y));
        stream.Write(Position.Z);
        stream.Write(Memo);
        stream.Write(TransferRequestedTime);
        stream.Write(NationJoinTime);
        stream.Write(ContributionPoint);
        stream.Write(GearScore);
        return stream;
    }
}

using AAEmu.Commons.Utils;
using AAEmu.Commons.Utils.DB;
using AAEmu.Game.Core.Managers.Id;
using AAEmu.Game.Core.Managers.World;
using AAEmu.Game.Core.Packets.G2C;
using AAEmu.Game.Models.Game;
using AAEmu.Game.Models.Game.Char;
using AAEmu.Game.Models.Game.Items;
using AAEmu.Game.Models.Game.Items.Actions;
using AAEmu.Game.Models.Game.Shipyard;
using AAEmu.Game.Models.Game.Skills;
using AAEmu.Game.Models.Game.World;
using AAEmu.Game.Models.Game.World.Transform;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Models.Tasks.Shipyard;
using AAEmu.Game.Utils.DB;

using MySql.Data.MySqlClient;

using NLog;

namespace AAEmu.Game.Core.Managers;

/// <summary>
/// Менеджер верфей, загружающий шаблоны верфей и этапы их строительства из таблиц
/// <c>shipyards</c> и <c>shipyard_steps</c> БД <c>compact.sqlite3</c>.
/// </summary>
public class ShipyardManager(ITaskManager taskManager, IObjectIdManager objectIdManager, IShipyardIdManager shipyardIdManager, IWorldManager worldManager, ITaxationsManager taxationsManager, ISkillManager skillManager) : Singleton<ShipyardManager>, IShipyardManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    public Dictionary<uint, ShipyardsTemplate> _shipyardsTemplate = [];
    private Dictionary<uint, Shipyard> _shipyard = [];
    private List<uint> _removedShipyards = [];
    private readonly List<PersistedShipyard> _persistedShipyards = [];

    private sealed class PersistedShipyard
    {
        public ulong Id;
        public uint TemplateId;
        public uint ObjId;
        public uint InstanceId;
        public uint ZoneId;
        public string OwnerName;
        public uint OwnerId;
        public FactionsEnum FactionId;
        public uint Type;
        public float X;
        public float Y;
        public float Z;
        public float Yaw;
        public int Money;
        public int Actions;
        public int Step;
        public int CurrentStep;
        public int NumAction;
        public int Hp;
        public long Spawned;
    }

    public void Initialize()
    {
        Logger.Info("Initialising Shipyard Manager...");
        SpawnPersistedShipyards();
        ShipyardTickStart();
    }

    private void ShipyardTickStart()
    {
        Logger.Info("ShipyardUpdateInfoTick: Started");

        var shipyardTickStartTask = new ShipyardTickTask();
        taskManager.Schedule(shipyardTickStartTask, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public Shipyard Create(Character owner, ShipyardData shipyardData)
    {
        if (!_shipyardsTemplate.TryGetValue(shipyardData.TemplateId, out var template))
            return null;

        var pos = owner.Transform.CloneAsSpawnPosition();
        pos.X = shipyardData.X;
        pos.Y = shipyardData.Y;
        pos.Z = shipyardData.Z;
        pos.Yaw = shipyardData.zRot;

        var objId = objectIdManager.GetNextId();
        var shipId = shipyardIdManager.GetNextId();
        var shipyard = new Shipyard
        {
            Transform = { InstanceId = owner.ParentWorld.Id }, TemplateId = shipyardData.TemplateId, // duplicate Id
            Id = shipyardData.TemplateId,
            ObjId = objId,
            Template = template,
            Faction = owner.Faction,
            Level = 30
        };
        shipyard.Hp = shipyard.MaxHp;
        shipyard.Name = owner.Name;
        shipyard.ModelId = template.ShipyardSteps[shipyardData.Step].ModelId;
        shipyard.Transform.ApplyWorldSpawnPosition(pos);

        shipyard.ShipyardData = new ShipyardData { Id = shipId, TemplateId = template.Id, X = pos.X, Y = pos.Y,
            Z = pos.Z,
            zRot = pos.Yaw,
            MoneyAmount = 0,
            Actions = shipyardData.Step,
            Type = template.OriginItemId,
            OwnerName = owner.Name,
            Type2 = owner.Id,
            Type3 = owner.Faction.Id,
            Spawned = DateTime.UtcNow,
            ObjId = objId,
            Hp = template.ShipyardSteps[shipyardData.Step].MaxHp * 100,
            Step = shipyardData.Step
        };

        // we will make checks for the availability of money and items to create a shipyard
        // and remove from the inventory items and money necessary for the construction of the shipyard
        if (!RemoveRequiredItems(shipyard))
        {
            owner.SendErrorMessage(ErrorMessageType.NotEnoughItem);
            return null;
        }

        _shipyard.Add(shipId, shipyard);
        shipyard.Spawn();

        return shipyard;
    }

    private bool RemoveRequiredItems(Shipyard shipyard)
    {
        var character = worldManager.GetCharacter(shipyard.ShipyardData.OwnerName);
        var designId = shipyard.Template.OriginItemId;
        var moneyOwed = taxationsManager.Taxations[(uint)shipyard.Template.TaxationId].Tax;

        if (!character.Inventory.CheckItems(SlotType.Inventory, designId, 1))
        {
            character.SendErrorMessage(ErrorMessageType.NotEnoughItem);
            Logger.Error("Not enough item Id={0}", designId);
            return false;
        }

        if (character.Money < moneyOwed)
        {
            character.SendErrorMessage(ErrorMessageType.NotEnoughMoney);
            return false;
        }

        var found = character.Inventory.Bag.GetAllItemsByTemplate(designId, -1, out var foundItems, out _);
        if (!found)
        {
            return false;
        }
        var reagents = skillManager.GetSkillReagentsBySkillId(foundItems[0].Template.UseSkillId);
        var skillProducts = skillManager.GetSkillProductsBySkillId(foundItems[0].Template.UseSkillId);
        if (reagents != null && skillProducts != null)
        {
            if (reagents.Count > 0)
            {
                // first check only
                var enough = true;
                foreach (var reagent in reagents)
                {
                    if (character.Inventory.CheckItems(SlotType.Inventory, reagent.ItemId, reagent.Amount))
                    {
                        continue;
                    }

                    enough = false;
                    Logger.Error("Not enough reagents Id={0}, Amount={1}", reagent.ItemId, reagent.Amount);
                }
                if (!enough)
                {
                    return false;
                }
                foreach (var reagent in reagents)
                {
                    character.Inventory.Bag.ConsumeItem(ItemTaskType.SkillReagents, reagent.ItemId, reagent.Amount, null);
                }
            }
            // maybe not needed
            if (skillProducts.Count > 0)
            {
                foreach (var product in skillProducts)
                {
                    character.Inventory.Bag.AcquireDefaultItem(ItemTaskType.SkillEffectGainItem, product.ItemId, product.Amount);
                }
            }
        }
        else
        {
            Logger.Error("Could not find Reagents/Products for Template[{0}]", foundItems[0].Template.UseSkillId);
            return false;
        }

        character.Inventory.Bag.ConsumeItem(ItemTaskType.Shipyard, designId, 1, null);
        character.SubtractMoney(SlotType.Inventory, (int)moneyOwed, ItemTaskType.Shipyard);

        return true;
    }

    public void RemoveShipyard(Shipyard shipyard)
    {
        var shipId = (uint)shipyard.ShipyardData.Id;
        // Remove Shipyard from Shipyard tables
        _removedShipyards.Add(shipId);
        _shipyard.Remove(shipId);
        shipyardIdManager.ReleaseId(shipId);
        objectIdManager.ReleaseId(shipyard.ObjId);
        shipyard.Delete();
    }

    public void ShipyardCompleted(Shipyard shipyard)
    {
        var character = worldManager.GetCharacter(shipyard.ShipyardData.OwnerName);
        var found = character.Inventory.Bag.GetAllItemsByTemplate(shipyard.Template.ItemId, -1, out var foundItems, out _);
        if (found)
        {
            // calculate skillData
            var skillData = (SkillItem)SkillCaster.GetByType(SkillCasterType.Item);
            skillData.ItemId = foundItems[0].Id;
            shipyard.ParentWorld.SlaveManager.Create(character, skillData, true, shipyard.Transform);
        }
        RemoveShipyard(shipyard);
    }

    public void ShipyardCompletedTask(Shipyard shipyard)
    {
        var character = worldManager.GetCharacter(shipyard.ShipyardData.OwnerName);
        character.Inventory.Bag.AcquireDefaultItem(ItemTaskType.Shipyard, shipyard.Template.ItemId, 1, 0);
        var shipyardCompleteTask = new ShipyardCompleteTask { _shipyard = shipyard };

        shipyard.ShipyardData.Step = 1000; // last step, the ceremony of launching the ship
        character.BroadcastPacket(new SCShipyardStatePacket(shipyard.ShipyardData), true);

        var animTime = shipyard.Template.CeremonyAnimTime;
        taskManager.Schedule(shipyardCompleteTask, TimeSpan.FromMilliseconds(animTime));
    }

    public void ShipyardTick()
    {
        foreach (var shipyard in _shipyard)
        {
            UpdateShipyardInfo(shipyard.Value);
        }
    }

    private void UpdateShipyardInfo(Shipyard shipyard)
    {
        var isDecaying = DateTime.UtcNow >= shipyard.ShipyardData.Spawned.AddDays(3);

        SetProtectionBuff(shipyard, isDecaying);
        SetDecayBuff(shipyard, isDecaying);
    }

    private void SetProtectionBuff(Shipyard shipyard, bool isDecay)
    {
        if (!isDecay)
        {
            var duration = shipyard.ShipyardData.Spawned - DateTime.UtcNow;
            var mins = Math.Round(duration.TotalMinutes) * 60000;

            var timeleft = shipyard.Template.TaxDuration + mins;

            if (shipyard.Buffs.CheckBuff((uint)BuffConstants.TaxProtection))
                return;

            var protectionBuffTemplate = skillManager.GetBuffTemplate((uint)BuffConstants.TaxProtection);
            if (protectionBuffTemplate != null)
            {
                var casterObj = new SkillCasterUnit(shipyard.ObjId);
                shipyard.Buffs.AddBuff(new Buff(shipyard, shipyard, casterObj, protectionBuffTemplate, null, DateTime.UtcNow), 0, (int)timeleft);
            }
            else
            {
                Logger.Error("Unable to find Protection Buff template");
            }
        }
        else
        {
            if (shipyard.Buffs.CheckBuff((uint)BuffConstants.TaxProtection))
                shipyard.Buffs.RemoveBuff((uint)BuffConstants.TaxProtection);
        }
    }

    private void SetDecayBuff(Shipyard shipyard, bool isDecay)
    {
        if (isDecay)
        {
            if (shipyard.Buffs.CheckBuff((uint)BuffConstants.Deterioration))
            {
                shipyard.ReduceCurrentHp(shipyard, 7);
                var character = worldManager.GetCharacter(shipyard.ShipyardData.OwnerName);
                character.SendPacket(new SCUnitStatePacket(shipyard));
                character.SendPacket(new SCShipyardStatePacket(shipyard.ShipyardData));

                return;
            }

            var protectionBuffTemplate = skillManager.GetBuffTemplate((uint)BuffConstants.Deterioration);
            if (protectionBuffTemplate != null)
            {
                var casterObj = new SkillCasterUnit(shipyard.ObjId);
                shipyard.Buffs.AddBuff(new Buff(shipyard, shipyard, casterObj, protectionBuffTemplate, null, DateTime.UtcNow));
            }
            else
            {
                Logger.Error("Unable to find Deterioration Debuff template");
            }
        }
        else
        {
            if (shipyard.Buffs.CheckBuff((uint)BuffConstants.Deterioration))
                shipyard.Buffs.RemoveBuff((uint)BuffConstants.Deterioration);
        }
    }

    public void Load()
    {
        Logger.Info("Loading Shipyards...");
        using (var connection = SQLite.CreateConnection())
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM shipyards";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new ShipyardsTemplate
                        {
                            Id = reader.GetUInt32("id"),
                            Name = reader.GetString("name"),
                            MainModelId = reader.GetUInt32("main_model_id"),
                            ItemId = reader.GetUInt32("item_id"),
                            CeremonyAnimTime = reader.GetInt32("ceremony_anim_time"),
                            SpawnOffsetFront = reader.GetFloat("spawn_offset_front"),
                            SpawnOffsetZ = reader.GetFloat("spawn_offset_z"),
                            BuildRadius = reader.GetInt32("build_radius"),
                            TaxDuration = reader.GetInt32("tax_duration", 0),
                            OriginItemId = reader.GetUInt32("origin_item_id", 0),
                            TaxationId = reader.GetInt32("taxation_id"),
                            CeremonyAnimKey = reader.GetString("ceremony_anim_key"),
                            CeremonyModelId = reader.GetUInt32("ceremony_model_id")
                        };
                        _shipyardsTemplate.Add(template.Id, template);
                    }
                }
            }
            Logger.Info("Loaded {0} shipyards", _shipyardsTemplate.Count);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM shipyard_steps";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new ShipyardSteps
                        {
                            Id = reader.GetUInt32("id"),
                            ShipyardId = reader.GetUInt32("shipyard_id"),
                            Step = reader.GetInt32("step"),
                            ModelId = reader.GetUInt32("model_id"),
                            SkillId = reader.GetUInt32("skill_id"),
                            NumActions = reader.GetInt32("num_actions"),
                            MaxHp = reader.GetInt32("max_hp")
                        };
                        if (_shipyardsTemplate.TryGetValue(template.ShipyardId, out var value))
                        {
                            value.ShipyardSteps.Add(template.Step, template);
                        }
                    }
                }
            }
        }

        LoadPersistedShipyards();
    }

    private void LoadPersistedShipyards()
    {
        try
        {
            using var connection = MySQL.CreateConnection();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT * FROM shipyards";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                _persistedShipyards.Add(new PersistedShipyard
                {
                    Id = reader.GetUInt64("id"),
                    TemplateId = reader.GetUInt32("template_id"),
                    ObjId = reader.GetUInt32("obj_id"),
                    InstanceId = reader.GetUInt32("instance_id"),
                    ZoneId = reader.GetUInt32("zone_id"),
                    OwnerName = reader.GetString("owner_name"),
                    OwnerId = reader.GetUInt32("owner_id"),
                    FactionId = (FactionsEnum)reader.GetUInt32("faction_id"),
                    Type = reader.GetUInt32("type"),
                    X = reader.GetFloat("x"),
                    Y = reader.GetFloat("y"),
                    Z = reader.GetFloat("z"),
                    Yaw = reader.GetFloat("yaw"),
                    Money = reader.GetInt32("money"),
                    Actions = reader.GetInt32("actions"),
                    Step = reader.GetInt32("step"),
                    CurrentStep = reader.GetInt32("current_step"),
                    NumAction = reader.GetInt32("num_action"),
                    Hp = reader.GetInt32("hp"),
                    Spawned = reader.GetInt64("spawned")
                });
            }

            Logger.Info("Loaded {0} persisted shipyards", _persistedShipyards.Count);
        }
        catch (Exception exception)
        {
            // A database without the update keeps shipyards in memory for this run.
            Logger.Error(exception, "Failed to load persisted shipyards");
        }
    }

    private void SpawnPersistedShipyards()
    {
        if (_persistedShipyards.Count == 0)
            return;

        var worlds = worldManager.GetWorlds();
        foreach (var record in _persistedShipyards.ToList())
        {
            var world = worlds.FirstOrDefault(w => w.Id == record.InstanceId);
            if (world == null)
                continue;

            var shipyard = CreateFromRecord(record, world);
            if (shipyard != null)
            {
                _shipyard[(uint)record.Id] = shipyard;
                shipyard.Spawn();
                Logger.Info("Restored shipyard {0} (template {1}) in world {2} at step {3}/{4}",
                    record.Id, record.TemplateId, record.InstanceId, record.CurrentStep, record.NumAction);
            }
            else
            {
                Logger.Warn("Could not restore shipyard {0} (template {1})", record.Id, record.TemplateId);
            }

            _persistedShipyards.Remove(record);
        }
    }

    private Shipyard CreateFromRecord(PersistedShipyard record, WorldInstance world)
    {
        if (!_shipyardsTemplate.TryGetValue(record.TemplateId, out var template) ||
            template.ShipyardSteps.Count == 0)
            return null;

        var shipyard = new Shipyard
        {
            ParentWorld = world,
            TemplateId = record.TemplateId,
            Id = record.TemplateId,
            ObjId = record.ObjId,
            Template = template,
            Level = 30,
            Name = record.OwnerName ?? string.Empty
        };

        shipyard.Faction = FactionManager.Instance.GetFaction(record.FactionId);

        var pos = new WorldSpawnPosition
        {
            WorldId = world.Template.Id,
            ZoneId = record.ZoneId,
            X = record.X,
            Y = record.Y,
            Z = record.Z,
            Yaw = record.Yaw
        };
        shipyard.Transform.ApplyWorldSpawnPosition(pos, record.InstanceId);

        shipyard.ShipyardData = new ShipyardData
        {
            Id = record.Id,
            TemplateId = record.TemplateId,
            X = record.X,
            Y = record.Y,
            Z = record.Z,
            zRot = record.Yaw,
            MoneyAmount = record.Money,
            Actions = record.Actions,
            Type = record.Type,
            Type2 = record.OwnerId,
            OwnerName = record.OwnerName,
            Type3 = record.FactionId,
            Spawned = FromUnix(record.Spawned),
            ObjId = record.ObjId,
            Hp = record.Hp,
            Step = record.Step
        };

        shipyard.RestoreProgress(record.CurrentStep, record.NumAction);
        shipyard.Hp = record.Hp > 0 ? Math.Min(record.Hp, shipyard.MaxHp) : shipyard.MaxHp;
        shipyard.IsDirty = false;
        return shipyard;
    }

    /// <summary>Persists every live shipyard and deletes the removed ones.</summary>
    public int Save(MySqlConnection connection, MySqlTransaction transaction)
    {
        var saved = 0;
        try
        {
            foreach (var removedId in _removedShipyards)
            {
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = "DELETE FROM shipyards WHERE `id` = @id";
                delete.Parameters.AddWithValue("@id", removedId);
                delete.ExecuteNonQuery();
            }

            _removedShipyards.Clear();

            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var shipyard in _shipyard.Values)
            {
                var data = shipyard.ShipyardData;
                if (data == null)
                    continue;

                using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText =
                    "REPLACE INTO shipyards (`id`, `template_id`, `obj_id`, `instance_id`, `zone_id`, " +
                    "`owner_name`, `owner_id`, `faction_id`, `type`, `x`, `y`, `z`, `yaw`, `money`, " +
                    "`actions`, `step`, `current_step`, `num_action`, `hp`, `spawned`, `updated`) VALUES (" +
                    "@id, @template, @obj, @instance, @zone, @ownerName, @ownerId, @faction, @type, " +
                    "@x, @y, @z, @yaw, @money, @actions, @step, @currentStep, @numAction, @hp, @spawned, @updated)";
                command.Parameters.AddWithValue("@id", data.Id);
                command.Parameters.AddWithValue("@template", data.TemplateId);
                command.Parameters.AddWithValue("@obj", shipyard.ObjId);
                command.Parameters.AddWithValue("@instance", shipyard.Transform.InstanceId);
                command.Parameters.AddWithValue("@zone", shipyard.Transform.ZoneId);
                command.Parameters.AddWithValue("@ownerName", data.OwnerName ?? string.Empty);
                command.Parameters.AddWithValue("@ownerId", data.Type2);
                command.Parameters.AddWithValue("@faction", (uint)data.Type3);
                command.Parameters.AddWithValue("@type", data.Type);
                command.Parameters.AddWithValue("@x", data.X);
                command.Parameters.AddWithValue("@y", data.Y);
                command.Parameters.AddWithValue("@z", data.Z);
                command.Parameters.AddWithValue("@yaw", data.zRot);
                command.Parameters.AddWithValue("@money", data.MoneyAmount);
                command.Parameters.AddWithValue("@actions", data.Actions);
                command.Parameters.AddWithValue("@step", data.Step);
                command.Parameters.AddWithValue("@currentStep", shipyard.CurrentStep);
                command.Parameters.AddWithValue("@numAction", shipyard.NumAction);
                command.Parameters.AddWithValue("@hp", shipyard.Hp);
                command.Parameters.AddWithValue("@spawned", ToUnix(data.Spawned));
                command.Parameters.AddWithValue("@updated", now);
                command.ExecuteNonQuery();

                shipyard.IsDirty = false;
                saved++;
            }
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Failed to save shipyards");
        }

        return saved;
    }

    private static DateTime FromUnix(long seconds) =>
        seconds <= 0 ? DateTime.UtcNow : DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;

    private static long ToUnix(DateTime value) =>
        value <= DateTime.MinValue ? 0 : new DateTimeOffset(value.ToUniversalTime()).ToUnixTimeSeconds();
}

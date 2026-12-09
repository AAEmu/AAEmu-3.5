using System.Numerics;

using AAEmu.Commons.Utils;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Models.Game.World.Zones;
using AAEmu.Game.Models.StaticValues;
using AAEmu.Game.Utils.DB;

using NLog;

namespace AAEmu.Game.Core.Managers.World;

/// <summary>
/// Менеджер зон, загружающий данные из таблиц <c>zones</c>, <c>zone_groups</c>,
/// <c>conflict_zones</c>, <c>zone_group_banned_tags</c> и <c>zone_climate_elems</c> БД <c>compact.sqlite3</c>.
/// </summary>
public class ZoneManager(IWorldManager worldManager) : Singleton<ZoneManager>, IZoneManager
{
    private static Logger Logger { get; } = LogManager.GetCurrentClassLogger();

    private Dictionary<uint, uint> _zoneIdToKey;
    private Dictionary<uint, Zone> _zones;
    private Dictionary<uint, ZoneGroup> _groups;
    private Dictionary<ushort, ZoneConflict> _conflicts;
    private Dictionary<uint, SiegeSchedule> _siegeZones;
    private Dictionary<uint, SiegeSetting> _siegeSettings;
    private Dictionary<uint, SiegeItem> _siegeItems;
    private Dictionary<uint, ZoneGroupBannedTag> _groupBannedTags;
    private Dictionary<uint, ZoneClimateElem> _climateElem;

    public ZoneConflict[] GetConflicts() => _conflicts.Values.ToArray();

    /// <summary>Weekly siege schedules, one per siege territory.</summary>
    public IReadOnlyCollection<SiegeSchedule> GetSiegeZones() => _siegeZones.Values;

    public SiegeSchedule GetSiegeZone(uint zoneGroupId) => _siegeZones.GetValueOrDefault(zoneGroupId);

    /// <summary>
    /// Authored roster row for a defender holding <paramref name="totalCastles"/> dominions.
    /// Returns null when the row is absent.
    /// </summary>
    public SiegeSetting GetSiegeSetting(uint totalCastles) =>
        _siegeSettings.GetValueOrDefault(totalCastles);

    /// <summary>The authored usage row of a siege item, or null when it is unrestricted.</summary>
    public SiegeItem GetSiegeItem(uint itemId) => _siegeItems.GetValueOrDefault(itemId);

    public Zone GetZoneById(uint zoneId)
    {
        return _zoneIdToKey.TryGetValue(zoneId, out var value) ? _zones[value] : null;
    }

    public Zone GetZoneByKey(uint zoneKey)
    {
        return _zones.TryGetValue(zoneKey, out var zone) ? zone : null;
    }

    public ZoneGroup GetZoneGroupById(uint zoneId)
    {
        return _groups.TryGetValue(zoneId, out var group) ? group : null;
    }

    public List<uint> GetZoneKeysInZoneGroupById(uint zoneGroupId)
    {
        var res = new List<uint>();
        foreach (var z in _zones)
            if (z.Value.GroupId == zoneGroupId)
                res.Add(z.Value.ZoneKey);
        return res;
    }

    public uint GetTargetIdByZoneId(uint zoneId)
    {
        var zone = GetZoneByKey(zoneId);
        if (zone == null) return 0;
        var zoneGroup = GetZoneGroupById(zone.GroupId);
        return zoneGroup?.TargetId ?? 0;
    }

    /// <summary>
    /// Загружает зоны, группы зон, конфликтные зоны, запрещённые теги и элементы климата.
    /// </summary>
    /// <remarks>
    /// Схемы таблиц (проверены по compact.sqlite3):
    /// <list type="bullet">
    ///   <item><description><c>zones</c>: id (PK), name, zone_key, group_id, closed, faction_id, zone_climate_id, display_text</description></item>
    ///   <item><description><c>zone_groups</c>: id (PK), name, x, y, w, h, target_id, faction_id, faction_chat_region_id, pirate_desperado, fishing_sea_loot_pack_id, fishing_land_loot_pack_id, buff_id, display_text, enable_physics_collision_damage, image_map, sound_id, sound_pack_id</description></item>
    ///   <item><description><c>conflict_zones</c>: zone_group_id, num_kills_0..4, no_kill_min_0..4, conflict_min, war_min, peace_min, peace_protected_faction_id, nuia_return_point_id, harihara_return_point_id, war_tower_def_id, closed, auto_team, auto_team_dismiss, nation_return_point_id, pirate_return_point_id, war_chaos, war_st_hour_0..4, war_st_min_0..4, peace_tower_def_id, war_drop_mul, war_gold_mul, peace_drop_mul, peace_gold_mul, num_npc_kills_0..4, num_quest_completions_0..4, zone_damage_multiplier_kind_id</description></item>
    ///   <item><description><c>zone_group_banned_tags</c>: id (PK), zone_group_id, tag_id, banned_periods_id, usage</description></item>
    ///   <item><description><c>zone_climate_elems</c>: id (PK), zone_climate_id, climate_id</description></item>
    /// </list>
    /// </remarks>
    public void Load()
    {
        _zoneIdToKey = [];
        _zones = [];
        _groups = [];
        _conflicts = [];
        _siegeZones = [];
        _siegeSettings = [];
        _siegeItems = [];
        _groupBannedTags = [];
        _climateElem = [];
        Logger.Info("Loading ZoneManager...");
        using (var connection = SQLite.CreateConnection())
        {
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM zones";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new Zone
                        {
                            Id = reader.GetUInt32("id"),
                            Name = reader.GetString("name"),
                            ZoneKey = reader.GetUInt32("zone_key"),
                            GroupId = reader.GetUInt32("group_id", 0),
                            Closed = reader.GetBoolean("closed", true),
                            FactionId = (FactionsEnum)reader.GetUInt32("faction_id", 0),
                            ZoneClimateId = reader.GetUInt32("zone_climate_id", 0),
                            DisplayText = reader.GetString("display_text")
                        };
                        _zoneIdToKey.Add(template.Id, template.ZoneKey);
                        _zones.Add(template.ZoneKey, template);
                    }
                }
            }

            Logger.Info("Loaded {0} zones", _zones.Count);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM zone_groups";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new ZoneGroup
                        {
                            Id = reader.GetUInt32("id"),
                            Name = reader.GetString("name"),
                            X = reader.GetFloat("x"),
                            Y = reader.GetFloat("y"),
                            Width = reader.GetFloat("w"),
                            Height = reader.GetFloat("h"),
                            TargetId = reader.GetUInt32("target_id"),
                            FactionId = reader.GetUInt32("faction_id", 0),
                            FactionChatRegionId = reader.GetUInt32("faction_chat_region_id"),
                            PirateDesperado = reader.GetBoolean("pirate_desperado", true),
                            FishingSeaLootPackId = reader.GetUInt32("fishing_sea_loot_pack_id", 0),
                            FishingLandLootPackId = reader.GetUInt32("fishing_land_loot_pack_id", 0),
                            BuffId = reader.GetUInt32("buff_id", 0),
                            DisplayText = reader.GetString("display_text"),
                            EnablePhysicsCollisionDamage = reader.GetBoolean("enable_physics_collision_damage"),
                            ImageMap = reader.GetUInt32("image_map"),
                            SoundId = reader.GetUInt32("sound_id"),
                            SoundPackId = reader.GetUInt32("sound_pack_id")
                        };
                        _groups.Add(template.Id, template);
                    }
                }
            }

            Logger.Info("Loaded {0} groups", _groups.Count);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM conflict_zones";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var zoneGroupId = reader.GetUInt16("zone_group_id");
                        if (_groups.ContainsKey(zoneGroupId))
                        {
                            var template = new ZoneConflict(_groups[zoneGroupId]) { ZoneGroupId = zoneGroupId };

                            for (var i = 0; i < 5; i++)
                            {
                                template.NumKills[i] = reader.GetInt32($"num_kills_{i}");
                                template.NoKillMin[i] = reader.GetInt32($"no_kill_min_{i}");
                                template.WarStHour[i] = reader.GetInt32($"war_st_hour_{i}");
                                template.WarStMin[i] = reader.GetInt32($"war_st_min_{i}");
                                template.NumNpcKills[i] = reader.GetInt32($"num_npc_kills_{i}");
                                template.NumQuestCompletions[i] = reader.GetInt32($"num_quest_completions_{i}");
                            }

                            template.ConflictMin = reader.GetInt32("conflict_min");
                            template.WarMin = reader.GetInt32("war_min");
                            template.PeaceMin = reader.GetInt32("peace_min");

                            template.PeaceProtectedFactionId = reader.GetUInt32("peace_protected_faction_id", 0);
                            template.NuiaReturnPointId = reader.GetUInt32("nuia_return_point_id", 0);
                            template.HariharaReturnPointId = reader.GetUInt32("harihara_return_point_id", 0);
                            template.WarTowerDefId = reader.GetUInt32("war_tower_def_id", 0);
                            template.PeaceTowerDefId = reader.GetUInt32("peace_tower_def_id", 0);
                            template.Closed = reader.GetBoolean("closed", true);
                            template.AutoTeam = reader.GetBoolean("auto_team");
                            template.AutoTeamDismiss = reader.GetBoolean("auto_team_dismiss");
                            template.NationReturnPointId = reader.GetUInt32("nation_return_point_id", 0);
                            template.PirateReturnPointId = reader.GetUInt32("pirate_return_point_id", 0);
                            template.WarChaos = reader.GetBoolean("war_chaos");
                            template.WarDropMul = reader.GetFloat("war_drop_mul");
                            template.WarGoldMul = reader.GetFloat("war_gold_mul");
                            template.PeaceDropMul = reader.GetFloat("peace_drop_mul");
                            template.PeaceGoldMul = reader.GetFloat("peace_gold_mul");
                            template.ZoneDamageMultiplierKindId = reader.GetUInt32("zone_damage_multiplier_kind_id", 0);

                            _groups[zoneGroupId].Conflict = template;
                            _conflicts.Add(zoneGroupId, template);

                            // Only do intial setup when the zone isn't closed
                            if (!template.Closed)
                            {
                                // A zone with a kill counter starts at Tension (kills climb to
                                // Conflict); a zone without one starts in Conflict with the
                                // authored timer. Closed zones stay at Tension.
                                if (ZoneConflictRules.StartsInConflict(template.Closed, template.NumKills))
                                    template.SetState(ZoneConflictType.Conflict);
                            }
                        }
                        else
                            Logger.Warn("ZoneGroupId: {0} doesn't exist for conflict", zoneGroupId);
                    }
                }
            }

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM siege_zones";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var schedule = new SiegeSchedule
                        {
                            ZoneGroupId = reader.GetUInt32("zone_group_id"),
                            DeclareItemId = reader.GetUInt32("declare_item_id", 0),
                            DefenseMerchantId = reader.GetUInt32("defense_merchant_id", 0),
                            DefenseTicketId = reader.GetUInt32("defense_ticket_id", 0),
                            DominionMerchantId = reader.GetUInt32("dominion_merchant_id", 0),
                            MonumentDoodadId = reader.GetUInt32("monument_doodad_id", 0),
                            OffenseMerchantId = reader.GetUInt32("offense_merchant_id", 0),
                            OffenseTicketId = reader.GetUInt32("offense_ticket_id", 0),
                            OpenDurationHours = reader.GetInt32("open_duration_hours"),
                            OpenHour = reader.GetInt32("open_hour"),
                            OpenWeekday = reader.GetInt32("open_weekday"),
                            PayHour = reader.GetInt32("pay_hour"),
                            PayMin = reader.GetInt32("pay_min"),
                            PayWeekday = reader.GetInt32("pay_weekday"),
                            ReinforceDefenseDelayMins = reader.GetInt32("reinforce_defense_delay_mins"),
                            SiegeDays = reader.GetInt32("siege_days"),
                            SiegeHours = reader.GetInt32("siege_hours"),
                            SiegeMins = reader.GetInt32("siege_mins"),
                            StartAuctionHour = reader.GetInt32("start_auction_hour"),
                            StartAuctionMin = reader.GetInt32("start_auction_min"),
                            StartAuctionWeekday = reader.GetInt32("start_auction_weekday"),
                            StartDeclareHour = reader.GetInt32("start_declare_hour"),
                            StartDeclareMin = reader.GetInt32("start_declare_min"),
                            StartDeclareWeekday = reader.GetInt32("start_declare_weekday"),
                            StartSiegeHour = reader.GetInt32("start_siege_hour"),
                            StartSiegeMin = reader.GetInt32("start_siege_min"),
                            StartSiegeWeekday = reader.GetInt32("start_siege_weekday"),
                            StartWarmupHour = reader.GetInt32("start_warmup_hour"),
                            StartWarmupMin = reader.GetInt32("start_warmup_min"),
                            StartWarmupWeekday = reader.GetInt32("start_warmup_weekday")
                        };

                        for (var i = 1; i <= 5; i++)
                            schedule.SetPayItem(i - 1, reader.GetUInt32($"pay_item{i}_id", 0), reader.GetInt32($"pay_item{i}_num"));

                        _siegeZones[schedule.ZoneGroupId] = schedule;
                    }
                }
            }

            Logger.Info("Loaded {0} siege zones", _siegeZones.Count);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM siege_settings";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var setting = new SiegeSetting
                        {
                            TotalCastles = reader.GetUInt32("total_castles"),
                            NumDefenders = reader.GetUInt32("num_defenders"),
                            NumReinforcements = reader.GetUInt32("num_reinforcements")
                        };
                        _siegeSettings[setting.TotalCastles] = setting;
                    }
                }
            }

            Logger.Info("Loaded {0} siege settings", _siegeSettings.Count);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM siege_items";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var item = new SiegeItem
                        {
                            ItemId = reader.GetUInt32("id"),
                            DuringDeclare = reader.GetBoolean("during_declare"),
                            DuringNoDominion = reader.GetBoolean("during_no_dominion"),
                            DuringPeace = reader.GetBoolean("during_peace"),
                            OutsideSiegeZone = reader.GetBoolean("outside_siege_zone"),
                            OutsideSiegeAreaDuringWarmup = reader.GetBoolean("outside_siege_area_during_warmup"),
                            OutsideSiegeAreaDuringSiege = reader.GetBoolean("outside_siege_area_during_siege"),
                            SiegeCircleDuringWarmup = reader.GetBoolean("siege_circle_during_warmup"),
                            SiegeCircleDuringSiege = reader.GetBoolean("siege_circle_during_siege"),
                            OffenseHqDuringWarmup = reader.GetBoolean("offense_hq_during_warmup"),
                            OffenseHqDuringSiege = reader.GetBoolean("offense_hq_during_siege"),
                            DefenseHqDuringWarmup = reader.GetBoolean("defense_hq_during_warmup"),
                            DefenseHqDuringSiege = reader.GetBoolean("defense_hq_during_siege"),
                            Usage = reader.GetString("usage", string.Empty)
                        };
                        _siegeItems[item.ItemId] = item;
                    }
                }
            }

            Logger.Info("Loaded {0} siege items", _siegeItems.Count);

            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM zone_group_banned_tags";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new ZoneGroupBannedTag
                        {
                            Id = reader.GetUInt32("id"),
                            ZoneGroupId = reader.GetUInt32("zone_group_id"),
                            TagId = reader.GetUInt32("tag_id"),
                            BannedPeriodsId = reader.GetUInt32("banned_periods_id"),
                            Usage = reader.GetString("usage")
                        };
                        _groupBannedTags.Add(template.Id, template);
                    }
                }
            }

            Logger.Info("Loaded {0} group banned tags", _groupBannedTags.Count);
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "SELECT * FROM zone_climate_elems";
                command.Prepare();
                using (var reader = new SQLiteWrapperReader(command.ExecuteReader()))
                {
                    while (reader.Read())
                    {
                        var template = new ZoneClimateElem
                        {
                            Id = reader.GetUInt32("id"),
                            ZoneClimateId = reader.GetUInt32("zone_climate_id"),
                            ClimateId = (Climate)reader.GetUInt32("climate_id")
                        };
                        _climateElem.Add(template.Id, template);
                    }
                }
            }

            Logger.Info("Loaded {0} climate elems", _climateElem.Count);
        }
    }

    public Vector2 GetZoneOriginCell(uint zoneId)
    {
        var world = worldManager.GetWorldTemplateByZoneKey(zoneId);
        if (world?.XmlWorldZones.TryGetValue(zoneId, out var xmlZone) ?? false)
        {
            return new Vector2(xmlZone.OriginX, xmlZone.OriginY);
        }
        return new Vector2();
    }

    /// <summary>
    /// translate the local coordinates to the world coordinates using the original coordinates of the cells for the zone
    /// </summary>
    /// <param name="zoneId">zoneKey</param>
    /// <param name="point">offset inside the zone</param>
    /// <returns></returns>
    public Vector3 ConvertToWorldCoordinates(uint zoneId, Vector3 point)
    {
        var origin = GetZoneOriginCell(zoneId);

        var newX = origin.X * 1024f + point.X;
        var newY = origin.Y * 1024f + point.Y;

        return new Vector3(newX, newY, point.Z);
    }

    public List<Climate> GetClimatesByZone(Zone zone)
    {
        var res = new List<Climate>();
        foreach (var zoneClimateElem in _climateElem.Values)
        {
            if (zoneClimateElem.ZoneClimateId == zone.ZoneClimateId)
                res.Add(zoneClimateElem.ClimateId);
        }
        return res;
    }

    /// <summary>
    /// Checks if a doodad is located in a matching climate
    /// </summary>
    /// <param name="doodad"></param>
    /// <returns>Returns true if the doodad can have a growth time bonus, false if out of climate, or no climate defined for the doodad</returns>
    public bool DoodadHasMatchingClimate(Doodad doodad)
    {
        // If no climate defined, then don't give a bonus
        if (doodad.Template.ClimateId == Climate.Any || doodad.Template.ClimateId == Climate.Any)
            return false;

        // Get doodad's zone (if missing zoneId (key)
        if (doodad.Transform.ZoneId <= 0)
        {
            // If ZoneId wasn't set yet, calculate it
            var zoneId = worldManager.GetZoneId(doodad.ParentWorld.Template, doodad.Transform.World.Position.X, doodad.Transform.World.Position.Y);
            doodad.Transform.ZoneId = zoneId;
        }
        var zone = GetZoneByKey(doodad.Transform.ZoneId);

        // If zone lookup failed, assume no matching climate
        if (zone == null)
        {
            // Optionally: log debug about missing zone id
            return false;
        }

        // Get the climates list for this zone
        var zoneClimates = GetClimatesByZone(zone);

        // Check if it's in there
        return zoneClimates.Contains(doodad.Template.ClimateId);
    }
}

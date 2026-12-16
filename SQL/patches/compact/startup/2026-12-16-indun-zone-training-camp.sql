-- Training camp instance zone group (zone 144 instance_training_camp) is missing
-- from indun_zones in the compact 3.5 data. It is needed for hidden honor quests
-- 6003/6007/6012 and GM /enterinstance 144.
-- item_id must reference an existing item because indun_zones has a foreign key;
-- select_channel=1 also keeps the 1000-entry override used by system instances.
DELETE FROM indun_zones WHERE zone_group_id = 31;

INSERT INTO indun_zones
    (zone_group_id, client_driven, duel, enter_count, exp_panelty, has_graveyard,
     item_id, level_max, level_min, max_players, name, party_only, pvp,
     restore_item_time, select_channel)
VALUES
    (31, 0, 0, 1000, 0, 1,
     38707, 55, 1, 100, 'instance_training_camp', 0, 1,
     0, 1);

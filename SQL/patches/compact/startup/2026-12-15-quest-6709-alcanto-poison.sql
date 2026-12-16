-- Quest 6709: Scout Alcanto (15139) is supposed to be poisoned when the player arrives.
-- Without the initial debuff, item-use skill 27750 fails its TargetBuff(13639) requirement.
INSERT OR IGNORE INTO npc_initial_buffs (npc_id, buff_id) VALUES (15139, 13639);

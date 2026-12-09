-- AAEmu: replay-safe
-- Siege participants. `side` 0 = offense, 1 = defense (the territory owner).
-- Timestamps are Unix seconds UTC.

CREATE TABLE IF NOT EXISTS `dominion_siege_participants` (
  `zone_group_id` int unsigned NOT NULL,
  `character_id`  int unsigned NOT NULL,
  `expedition_id` int unsigned NOT NULL,
  `side`          tinyint unsigned NOT NULL DEFAULT 0,
  `joined_at`     bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (`zone_group_id`, `character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Siege participants';


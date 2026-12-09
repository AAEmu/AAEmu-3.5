-- AAEmu: replay-safe
-- Bound siege headquarters. `side` 0 = offense (the declaration camp), 1 = defense.
-- The doodad obj id is runtime-only; after a restart the row is rebound by its position.

CREATE TABLE IF NOT EXISTS `dominion_headquarters` (
  `zone_group_id` int unsigned NOT NULL,
  `side`          tinyint unsigned NOT NULL DEFAULT 0,
  `template_id`   int unsigned NOT NULL DEFAULT 0,
  `obj_id`        int unsigned NOT NULL DEFAULT 0,
  `world_id`      int unsigned NOT NULL DEFAULT 0,
  `x`             float NOT NULL DEFAULT 0,
  `y`             float NOT NULL DEFAULT 0,
  `z`             float NOT NULL DEFAULT 0,
  `bound_at`      bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (`zone_group_id`, `side`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Siege headquarters bindings';

-- AAEmu: replay-safe
-- Persistent building health. One row per house; `updated` is Unix seconds UTC.

CREATE TABLE IF NOT EXISTS `housing_health` (
  `housing_id` int unsigned NOT NULL,
  `hp`         int NOT NULL DEFAULT 0,
  `updated`    bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (`housing_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Persistent building health';

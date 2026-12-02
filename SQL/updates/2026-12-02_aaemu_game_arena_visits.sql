-- AAEmu: replay-safe
CREATE TABLE IF NOT EXISTS `character_arena_visits` (
  `character_id` int unsigned NOT NULL,
  `zone_id` int NOT NULL,
  `battlefield_id` int unsigned NOT NULL,
  `visit_day` date NOT NULL,
  `visit_count` int NOT NULL,
  PRIMARY KEY (`character_id`, `zone_id`, `battlefield_id`)
) ENGINE=InnoDB;

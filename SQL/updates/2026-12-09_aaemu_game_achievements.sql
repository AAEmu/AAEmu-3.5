-- AAEmu: replay-safe
-- Per-character achievement state: the values the achievement engine has reported for the
-- content's `char_records` rows, and the progress/completion of each achievement.
--
-- `character_records.value` is BIGINT because the content stores -1 as a "no target" sentinel
-- and the store keeps the highest value ever reported.
-- `character_achievements.completed_at` is NULL while the achievement is still in progress and
-- the UTC timestamp once it was earned.

CREATE TABLE IF NOT EXISTS `character_records` (
  `owner`     int unsigned NOT NULL COMMENT 'Character whose record this is',
  `record_id` int unsigned NOT NULL COMMENT 'CharRecords.Id from game data',
  `value`     bigint NOT NULL DEFAULT 0 COMMENT 'Highest value the engine reported for this record',
  PRIMARY KEY (`owner`, `record_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Per-character achievement record values';

CREATE TABLE IF NOT EXISTS `character_achievements` (
  `owner`          int unsigned NOT NULL COMMENT 'Character whose progress this is',
  `achievement_id` int unsigned NOT NULL COMMENT 'Achievements.Id from game data',
  `amount`         int NOT NULL DEFAULT 0 COMMENT 'How far the character has got',
  `completed_at`   datetime DEFAULT NULL COMMENT 'When it was earned; NULL while in progress',
  PRIMARY KEY (`owner`, `achievement_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Per-character achievement progress';

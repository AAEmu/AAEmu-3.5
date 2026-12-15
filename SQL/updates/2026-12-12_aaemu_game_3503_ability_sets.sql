-- AAEmu: replay-safe
-- 3.5 skillsaver (ability set): three slots, high abilities stored with each slot.
-- Empty ability sentinel is 13 (AbilityType.None) in the 3.5 client, not 30 (10.x).
SET @ability_set_slot_count_ddl = IF(
  EXISTS (
    SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'characters' AND COLUMN_NAME = 'usable_abil_set_slot_count'
  ),
  'DO 0',
  'ALTER TABLE `characters` ADD COLUMN `usable_abil_set_slot_count` TINYINT UNSIGNED NOT NULL DEFAULT 1'
);
PREPARE ability_set_slot_count_update FROM @ability_set_slot_count_ddl;
EXECUTE ability_set_slot_count_update;
DEALLOCATE PREPARE ability_set_slot_count_update;

SET @ability_set_activation_ddl = IF(
  EXISTS (
    SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'characters' AND COLUMN_NAME = 'used_free_abil_set_activation'
  ),
  'DO 0',
  'ALTER TABLE `characters` ADD COLUMN `used_free_abil_set_activation` TINYINT UNSIGNED NOT NULL DEFAULT 0'
);
PREPARE ability_set_activation_update FROM @ability_set_activation_ddl;
EXECUTE ability_set_activation_update;
DEALLOCATE PREPARE ability_set_activation_update;

CREATE TABLE IF NOT EXISTS `ability_sets` (
  `owner`         INT UNSIGNED NOT NULL,
  `slot`          TINYINT UNSIGNED NOT NULL,
  `ability1`      TINYINT UNSIGNED NOT NULL DEFAULT 13,
  `ability2`      TINYINT UNSIGNED NOT NULL DEFAULT 13,
  `ability3`      TINYINT UNSIGNED NOT NULL DEFAULT 13,
  `high_ability1` TINYINT UNSIGNED NOT NULL DEFAULT 13,
  `high_ability2` TINYINT UNSIGNED NOT NULL DEFAULT 13,
  `high_ability3` TINYINT UNSIGNED NOT NULL DEFAULT 13,
  PRIMARY KEY (`owner`, `slot`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Saved ability sets (3.5 skillsaver)';

CREATE TABLE IF NOT EXISTS `ability_set_skills` (
  `owner`     INT UNSIGNED NOT NULL,
  `slot`      TINYINT UNSIGNED NOT NULL,
  `skill_id`  INT UNSIGNED NOT NULL,
  `is_passive` TINYINT(1) NOT NULL DEFAULT 0,
  PRIMARY KEY (`owner`, `slot`, `skill_id`, `is_passive`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Skills and passives stored in a saved ability set';

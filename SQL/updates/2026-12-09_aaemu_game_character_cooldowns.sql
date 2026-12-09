-- AAEmu: replay-safe
-- Skill and shared-tag cooldowns were runtime-only for everything except the two territorial
-- Memory Embers: a relog cleared them, so a character could recast a long cooldown at once.
-- `cooldown_type` 0 is an individual skill id (`skills.id`), 1 is a shared cooldown tag
-- (`skills.cooldown_tag_id`). `expires_at_ms` is an absolute Unix millisecond timestamp, so the
-- remaining time keeps running while the character is offline.
--
-- The legacy `character_skill_cooldowns` table is still read on login, so existing Memory Ember
-- rows survive the upgrade; new saves write both tables.

CREATE TABLE IF NOT EXISTS `character_cooldowns` (
  `character_id`  INT UNSIGNED NOT NULL COMMENT 'Character who owns this cooldown',
  `cooldown_type` TINYINT UNSIGNED NOT NULL COMMENT '0 = skill id, 1 = shared cooldown tag',
  `cooldown_id`   INT UNSIGNED NOT NULL COMMENT 'skills.id or skills.cooldown_tag_id',
  `expires_at_ms` BIGINT NOT NULL COMMENT 'Unix milliseconds UTC when the cooldown expires',
  PRIMARY KEY (`character_id`, `cooldown_type`, `cooldown_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Running skill / tag cooldowns, restored on login';

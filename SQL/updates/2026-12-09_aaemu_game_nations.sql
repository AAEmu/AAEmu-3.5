-- AAEmu: replay-safe (CREATE TABLE IF NOT EXISTS only).
-- Player nations and their relation overlay. `id` shares the expedition/faction id space;
-- membership is tracked by `expeditions.mother` and `characters.faction_id`.

CREATE TABLE IF NOT EXISTS `nations` (
  `id`                  int unsigned NOT NULL COMMENT 'Faction id; same id space as expeditions.id',
  `expedition_id`       int unsigned NOT NULL COMMENT 'Founding expedition',
  `owner_character_id`  int unsigned NOT NULL COMMENT 'King: the founding expedition owner',
  `owner_name`          varchar(128) NOT NULL,
  `name`                varchar(128) NOT NULL,
  `title`               varchar(1024) NOT NULL DEFAULT '',
  `content`             varchar(1024) NOT NULL DEFAULT '',
  `created_at`          bigint NOT NULL DEFAULT 0 COMMENT 'Unix seconds',
  `allow_change_name`   tinyint unsigned NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`),
  UNIQUE KEY `nations_name` (`name`),
  KEY `nations_expedition` (`expedition_id`),
  KEY `nations_owner` (`owner_character_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Player nations (top-level user factions)';

CREATE TABLE IF NOT EXISTS `nation_relations` (
  `nation_id`        int unsigned NOT NULL,
  `other_faction_id` int unsigned NOT NULL,
  `state`            tinyint unsigned NOT NULL COMMENT '1 hostile, 2 neutral, 3 friendly',
  `expire_at`        bigint NOT NULL DEFAULT 0 COMMENT 'Unix seconds; 0 = no expiry',
  `next_state`       tinyint unsigned NOT NULL DEFAULT 0 COMMENT 'State at expire_at',
  PRIMARY KEY (`nation_id`, `other_faction_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Nation relation overlay';

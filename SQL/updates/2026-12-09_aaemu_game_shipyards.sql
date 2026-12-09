-- AAEmu: replay-safe
-- Persistent player shipyards. One row per placed shipyard, including the live build step
-- (current_step/num_action) and its decay/protection state. Timestamps are Unix seconds UTC.

CREATE TABLE IF NOT EXISTS `shipyards` (
  `id`                  bigint unsigned NOT NULL,
  `template_id`         int unsigned NOT NULL,
  `obj_id`              int unsigned NOT NULL,
  `instance_id`         int unsigned NOT NULL DEFAULT 0,
  `zone_id`             int unsigned NOT NULL DEFAULT 0,
  `owner_name`          varchar(128) NOT NULL DEFAULT '',
  `owner_id`            int unsigned NOT NULL DEFAULT 0,
  `faction_id`          int unsigned NOT NULL DEFAULT 0,
  `type`                int unsigned NOT NULL DEFAULT 0,
  `x`                   float NOT NULL DEFAULT 0,
  `y`                   float NOT NULL DEFAULT 0,
  `z`                   float NOT NULL DEFAULT 0,
  `yaw`                 float NOT NULL DEFAULT 0,
  `money`               int NOT NULL DEFAULT 0,
  `actions`             int NOT NULL DEFAULT 0,
  `step`                int NOT NULL DEFAULT 0,
  `current_step`        int NOT NULL DEFAULT 0,
  `num_action`          int NOT NULL DEFAULT 0,
  `hp`                  int NOT NULL DEFAULT 0,
  `spawned`             bigint NOT NULL DEFAULT 0,
  `updated`             bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (`id`),
  KEY `idx_shipyards_instance` (`instance_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Persistent player shipyards';

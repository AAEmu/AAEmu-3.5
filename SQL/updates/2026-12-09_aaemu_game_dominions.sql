-- AAEmu: replay-safe
-- Persistent territory ownership for the Dominion UI. One row per zone group (territory);
-- timestamps are Unix seconds UTC. The siege calendar/participants are a later phase.

CREATE TABLE IF NOT EXISTS `dominions` (
  `zone_group_id`                 int unsigned NOT NULL,
  `tower_house_id`                int unsigned NOT NULL DEFAULT 0,
  `guard_tower_setting_id`        int unsigned NOT NULL DEFAULT 6,
  `owner_expedition_id`           int unsigned NOT NULL DEFAULT 0,
  `reign_start_at`                bigint NOT NULL DEFAULT 0,
  `last_siege_end_at`             bigint NOT NULL DEFAULT 0,
  `last_paid_at`                  bigint NOT NULL DEFAULT 0,
  `last_tax_rate_changed_at`      bigint NOT NULL DEFAULT 0,
  `last_national_tax_rate_changed_at` bigint NOT NULL DEFAULT 0,
  `tax_rate`                      int NOT NULL DEFAULT 50,
  `national_tax_rate`             smallint unsigned NOT NULL DEFAULT 500,
  `cur_house_tax_money`           int NOT NULL DEFAULT 0,
  `cur_hunt_tax_money`            int NOT NULL DEFAULT 0,
  `peace_tax_money`               int NOT NULL DEFAULT 0,
  `cur_house_tax_aa_point`        int NOT NULL DEFAULT 0,
  `peace_tax_aa_point`            int NOT NULL DEFAULT 0,
  `national_monument_db_id`       bigint NOT NULL DEFAULT 0,
  `national_monument_x`           float NOT NULL DEFAULT 0,
  `national_monument_y`           float NOT NULL DEFAULT 0,
  `national_monument_z`           float NOT NULL DEFAULT 0,
  `tower_obj_id`                  int unsigned NOT NULL DEFAULT 0,
  `house_x`                       float NOT NULL DEFAULT 0,
  `house_y`                       float NOT NULL DEFAULT 0,
  `house_z`                       float NOT NULL DEFAULT 0,
  PRIMARY KEY (`zone_group_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Persistent dominion territory ownership';

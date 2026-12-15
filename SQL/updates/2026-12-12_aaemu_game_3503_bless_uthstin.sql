-- AAEmu: replay-safe
-- Bless Uthstin per-character state (3.5). Fixed stat list, no pages (10.x-only).
CREATE TABLE IF NOT EXISTS `character_bless_uthstin` (
  `owner`             int unsigned NOT NULL,
  `applied_str`       int NOT NULL DEFAULT 0,
  `applied_dex`       int NOT NULL DEFAULT 0,
  `applied_sta`       int NOT NULL DEFAULT 0,
  `applied_int`       int NOT NULL DEFAULT 0,
  `applied_spi`       int NOT NULL DEFAULT 0,
  `normal_apply_count` int NOT NULL DEFAULT 0,
  `special_apply_count` int NOT NULL DEFAULT 0,
  `extend_max_stats`  int NOT NULL DEFAULT 0,
  `apply_extend_count` int NOT NULL DEFAULT 0,
  PRIMARY KEY (`owner`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Bless Uthstin stat changes (3.5)';

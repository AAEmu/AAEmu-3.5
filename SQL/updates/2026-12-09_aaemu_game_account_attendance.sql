-- AAEmu: replay-safe
-- Account-wide monthly attendance. The client receives one i64 Unix timestamp per day (31
-- slots); `SCDbAttendanceTime` carries the acknowledgement timestamp.

CREATE TABLE IF NOT EXISTS `account_attendance` (
  `account_id`  bigint unsigned NOT NULL,
  `year`        smallint unsigned NOT NULL,
  `month`       tinyint unsigned NOT NULL,
  `day`         tinyint unsigned NOT NULL,
  `attended_at` bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (`account_id`, `year`, `month`, `day`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Account-wide monthly attendance';

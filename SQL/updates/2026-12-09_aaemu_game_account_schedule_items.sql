-- AAEmu: replay-safe
-- Account-wide progress for the event timer bar (schedule_items).
-- `cumulated` is online seconds accrued toward the next receipt, capped at `give_term * 60`;
-- `gave` is the number of receipts already delivered; `updated` is Unix seconds UTC and doubles
-- as the daily reset key.

CREATE TABLE IF NOT EXISTS `account_schedule_items` (
  `account_id`  int unsigned NOT NULL,
  `schedule_id` int unsigned NOT NULL COMMENT 'schedule_items.id',
  `gave`        tinyint unsigned NOT NULL DEFAULT 0,
  `cumulated`   int unsigned NOT NULL DEFAULT 0,
  `updated`     bigint NOT NULL DEFAULT 0,
  PRIMARY KEY (`account_id`, `schedule_id`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COMMENT='Account-wide event timer progress';

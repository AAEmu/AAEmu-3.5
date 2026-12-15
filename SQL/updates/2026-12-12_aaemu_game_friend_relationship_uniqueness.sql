-- AAEmu: replay-safe
-- From the 10.x sample (2026-07-30). Prevents duplicate friend rows from racing
-- two concurrent adds; the server's friends table uses the same columns.
DELETE duplicate_row
FROM `friends` AS duplicate_row
INNER JOIN `friends` AS keeper
  ON keeper.`owner` = duplicate_row.`owner`
  AND keeper.`friend_id` = duplicate_row.`friend_id`
  AND keeper.`id` < duplicate_row.`id`;

SET @friends_unique_ddl = IF(
  EXISTS (
    SELECT 1 FROM information_schema.STATISTICS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'friends' AND INDEX_NAME = 'uk_friends_owner_friend'
  ),
  'DO 0',
  'ALTER TABLE `friends` ADD UNIQUE KEY `uk_friends_owner_friend` (`owner`, `friend_id`) USING BTREE'
);
PREPARE friends_unique_update FROM @friends_unique_ddl;
EXECUTE friends_unique_update;
DEALLOCATE PREPARE friends_unique_update;

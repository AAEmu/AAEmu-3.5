-- AAEmu: replay-safe
SET @expedition_contribution_ddl = IF(
  EXISTS (
    SELECT 1 FROM information_schema.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'expedition_members' AND COLUMN_NAME = 'contribution_point'
  ),
  'DO 0',
  'ALTER TABLE `expedition_members` ADD COLUMN `contribution_point` int NOT NULL DEFAULT 0'
);
PREPARE expedition_contribution_update FROM @expedition_contribution_ddl;
EXECUTE expedition_contribution_update;
DEALLOCATE PREPARE expedition_contribution_update;

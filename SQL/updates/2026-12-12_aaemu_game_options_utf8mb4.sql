-- AAEmu: replay-safe
-- From the 10.x sample (2026-09-05). Client-stored options can contain non-BMP text.
ALTER TABLE `options`
  MODIFY `value` TEXT CHARACTER SET utf8mb4 NOT NULL;

-- Sphere 2616 ("Q8197_floral offering place") belongs to quest 8149 component 35299 in 10.0 client data.
-- compact.sqlite3 maps sphere_quests row 1553 to old quest id 8197, so item-use skill 34454 could never
-- satisfy its AreaSphere requirement during quest 8149.
UPDATE sphere_quests SET quest_id = 8149 WHERE id = 1553 AND quest_id = 8197;

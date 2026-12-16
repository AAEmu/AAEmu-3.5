-- Sphere 1448 ("봉인석 위치") belongs to quest 3889 component 18562 (White Forest seal stone).
-- compact.sqlite3 maps sphere_quests row 789 to unrelated side quest 4280, so the AreaSphere
-- requirement of item-use skill 18017 could never be satisfied.
UPDATE sphere_quests SET quest_id = 3889 WHERE id = 789 AND quest_id = 4280;

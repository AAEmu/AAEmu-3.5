using System.Reflection;

using AAEmu.Commons.IO;
using AAEmu.Commons.Utils;
using AAEmu.Game.Core.Managers.UnitManagers;
using AAEmu.Game.GameData;
using AAEmu.Game.Models.Game.DoodadObj;
using AAEmu.Game.Physics.Static;
using AAEmu.Game.Utils.DB;

using Microsoft.Data.Sqlite;

namespace AAEmu.UnitTests.Game.Utils.DB;

public class CompactDatabasePatcherTests
{
    [Test]
    public async Task Apply_UsesFilenameOrderAndTracksEachDatabaseSeparately()
    {
        using var files = new PatchFiles();
        files.Execute("CREATE TABLE test_data (value TEXT NOT NULL)");
        files.WritePatch("002-update.sql", "UPDATE test_data SET value = value || ';second';");
        files.WritePatch("001-insert.sql", "INSERT INTO test_data VALUES ('first');");
        File.WriteAllText(Path.Combine(files.PatchDirectory, "..", "manual.sql"), "invalid SQL");

        CompactDatabasePatcher.Apply(files.Root);
        CompactDatabasePatcher.Apply(files.Root);

        await Assert.That((long)files.Scalar("SELECT count(*) FROM test_data")).IsEqualTo(1L);
        await Assert.That((string)files.Scalar("SELECT value FROM test_data")).IsEqualTo("first;second");

        File.Move(files.Database, files.Database + ".old");
        files.Execute("CREATE TABLE test_data (value TEXT NOT NULL)");
        CompactDatabasePatcher.Apply(files.Root);

        await Assert.That((string)files.Scalar("SELECT value FROM test_data")).IsEqualTo("first;second");
    }

    [Test]
    public async Task Apply_RollsBackFailedPatchAndRetriesItNextTime()
    {
        using var files = new PatchFiles();
        files.Execute("CREATE TABLE test_data (value INTEGER NOT NULL)");
        files.WritePatch("001-success.sql", "INSERT INTO test_data VALUES (1);");
        files.WritePatch("002-failure.sql", "INSERT INTO test_data VALUES (2); INSERT INTO missing_table VALUES (3);");
        files.WritePatch("003-next.sql", "INSERT INTO test_data VALUES (4);");

        var exception = Assert.Throws<InvalidOperationException>(() => CompactDatabasePatcher.Apply(files.Root));

        await Assert.That(exception.Message).Contains("002-failure.sql");
        await Assert.That((long)files.Scalar("SELECT sum(value) FROM test_data")).IsEqualTo(1L);

        files.WritePatch("002-failure.sql", "INSERT INTO test_data VALUES (2);");
        CompactDatabasePatcher.Apply(files.Root);

        await Assert.That((long)files.Scalar("SELECT sum(value) FROM test_data")).IsEqualTo(7L);
    }

    [Test]
    public async Task Apply_RollsBackStatementsBeforeAnUnexpectedCommit()
    {
        using var files = new PatchFiles();
        files.Execute("CREATE TABLE test_data (value INTEGER NOT NULL); INSERT INTO test_data VALUES (1);");
        files.WritePatch("001-commit.sql", "INSERT INTO test_data VALUES (2); COMMIT;");

        Exception failure = null;
        try
        {
            CompactDatabasePatcher.Apply(files.Root);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        await Assert.That((long)files.Scalar("SELECT sum(value) FROM test_data")).IsEqualTo(1L);
        await Assert.That((long)files.Scalar("SELECT count(*) FROM sql_patches_applied")).IsEqualTo(0L);
        await Assert.That(failure?.Message).Contains("001-commit.sql");
    }

    [Test]
    public async Task Apply_AllowsTriggerBodiesAndTransactionKeywordsInValues()
    {
        using var files = new PatchFiles();
        files.Execute("CREATE TABLE test_data (value TEXT NOT NULL); CREATE TABLE history (value TEXT NOT NULL);");
        files.WritePatch("001-trigger.sql", """
            CREATE TRIGGER record_insert AFTER INSERT ON test_data
            BEGIN
                INSERT INTO history VALUES (NEW.value);
            END;
            INSERT INTO test_data VALUES ('COMMIT;');
            """);

        CompactDatabasePatcher.Apply(files.Root);

        await Assert.That((string)files.Scalar("SELECT value FROM history")).IsEqualTo("COMMIT;");
    }

    [Test]
    public async Task Apply_ConcurrentStartsApplyEachPatchOnceInOrder()
    {
        using var files = new PatchFiles();
        files.Execute("CREATE TABLE test_data (value TEXT NOT NULL); INSERT INTO test_data VALUES ('old');");
        files.WritePatch("002-update.sql", "UPDATE test_data SET value = value || ';second' WHERE value = 'first';");
        files.WritePatch("001-insert.sql", "INSERT INTO test_data VALUES ('first');");

        using var start = new Barrier(2);
        await Task.WhenAll(Task.Run(Apply), Task.Run(Apply));

        await Assert.That((string)files.Scalar("SELECT group_concat(value, ',') FROM (SELECT value FROM test_data ORDER BY rowid)")).IsEqualTo("old,first;second");
        await Assert.That((long)files.Scalar("SELECT count(*) FROM sql_patches_applied")).IsEqualTo(2L);

        void Apply()
        {
            if (!start.SignalAndWait(TimeSpan.FromSeconds(10)))
                throw new TimeoutException("The second startup did not reach the barrier.");

            CompactDatabasePatcher.Apply(files.Root);
        }
    }

    [Test]
    public async Task Apply_LeavesTheReadOnlyServerTableWithoutAPatchJournal()
    {
        using var files = new PatchFiles();
        files.Execute("CREATE TABLE test_data (value INTEGER NOT NULL);");
        files.WritePatch("001-insert.sql", "INSERT INTO test_data VALUES (1);");
        using var serverTable = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(files.Root, "Data", "compact.server.table.sqlite3"),
            Pooling = false
        }.ToString());
        serverTable.Open();
        using var command = serverTable.CreateCommand();
        command.CommandText = "CREATE TABLE test_data (value INTEGER NOT NULL); INSERT INTO test_data VALUES (42);";
        command.ExecuteNonQuery();

        CompactDatabasePatcher.Apply(files.Root);

        command.CommandText = "SELECT value FROM test_data;";
        await Assert.That((long)command.ExecuteScalar()).IsEqualTo(42L);
        command.CommandText = "SELECT count(*) FROM sqlite_schema WHERE name = 'sql_patches_applied';";
        await Assert.That((long)command.ExecuteScalar()).IsEqualTo(0L);
    }

    [Test]
    public async Task Apply_FixesStartingSkillsUsingThePackagedPatch()
    {
        using var files = new PatchFiles();
        files.Execute("""
                      CREATE TABLE characters (id INTEGER, char_race_id INTEGER);
                      CREATE TABLE default_skills (id INTEGER, skill_id INTEGER);
                      CREATE TABLE character_default_skills (character_id INTEGER, default_skill_id INTEGER);
                      INSERT INTO characters VALUES (1, 1), (2, 1), (3, 3), (13, 8);
                      INSERT INTO default_skills VALUES (161, 35420);
                      INSERT INTO character_default_skills VALUES
                          (1, 165), (1, 167), (2, 165), (2, 167), (3, 168), (3, 169), (13, 162), (13, 170);
                      """);
        const string patchName = "2026-11-21-starting-action-skills.sql";
        File.Copy(Path.Combine(AppContext.BaseDirectory, "SQL", "patches", "compact", "startup", patchName),
            Path.Combine(files.PatchDirectory, patchName));

        CompactDatabasePatcher.Apply(files.Root);

        var links = files.Scalar("""
                                 SELECT group_concat(character_id || ':' || default_skill_id, ',')
                                 FROM (SELECT * FROM character_default_skills ORDER BY character_id, default_skill_id);
                                 """);
        await Assert.That((string)links).IsEqualTo("1:161,1:165,2:161,2:165,3:169,13:170");
    }

    [Test]
    public async Task CampfirePatchRestoresTheAuthoredCrowdBuffAndTag()
    {
        using var files = new PatchFiles();
        files.Execute("""
                      CREATE TABLE buffs (
                        id INT PRIMARY KEY, name TEXT, "desc" TEXT, duration INT, tick INT,
                        icon_id INT, fx_group_id INT, kind_id INT, system INT, active_weapon_id INT,
                        stack_rule_id INT, max_stack INT, save_rule_id INT, remove_on_death INT, remove_on_exempt INT,
                        crowd_friendly INT, crowd_hostile INT, crowd_number INT, scale REAL, scaleDuration REAL,
                        custom_dual_material_fade_time REAL, reflection_ratio INT, reflection_target_ratio INT,
                        psychokinesis_speed REAL, tick_area_angle INT, gliding_fall_speed_fast REAL,
                        gliding_fall_speed_normal REAL, gliding_fall_speed_slow REAL, gliding_land_height REAL,
                        gliding_lift_count INT, gliding_lift_duration REAL, gliding_lift_height REAL,
                        gliding_lift_speed REAL, gliding_lift_valid_time REAL, gliding_move_speed_fast REAL,
                        gliding_move_speed_normal REAL, gliding_move_speed_slow REAL, gliding_sliding_time REAL,
                        gliding_smooth_time REAL, gliding_startup_speed REAL, gliding_startup_time REAL
                      );
                      CREATE TABLE tagged_buffs (id INT PRIMARY KEY, buff_id INT, tag_id INT);
                      """);
        const string patchName = "2026-11-23-campfire-crowd-buff.sql";
        File.Copy(Path.Combine(AppContext.BaseDirectory, "SQL", "patches", "compact", "startup", patchName),
            Path.Combine(files.PatchDirectory, patchName));

        CompactDatabasePatcher.Apply(files.Root);
        CompactDatabasePatcher.Apply(files.Root);

        await Assert.That((long)files.Scalar("SELECT count(*) FROM buffs WHERE id=22659 AND duration=0 AND fx_group_id=836 AND system=1")).IsEqualTo(1L);
        await Assert.That((long)files.Scalar("SELECT count(*) FROM tagged_buffs WHERE buff_id=22659 AND tag_id=2480")).IsEqualTo(1L);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FlameEarringPatch_KeepsTheCorrectGradeBuff(bool hasEnlightenedBuff)
    {
        using var files = new PatchFiles();
        files.Execute("""
                      CREATE TABLE item_grade_buffs (id INT PRIMARY KEY, buff_id INT, item_grade_id INT, item_id INT);
                      INSERT INTO item_grade_buffs VALUES
                          (9001718, 7946, 7, 9001894), (9001864, 9001199, 8, 9001894), (9001858, 7946, 7, 31655);
                      """);
        if (hasEnlightenedBuff)
            files.Execute("INSERT INTO item_grade_buffs VALUES (9001863, 9001198, 7, 9001894)");

        const string patchName = "2026-11-25-enlightened-flame-earring-grade-buff.sql";
        File.Copy(Path.Combine(AppContext.BaseDirectory, "SQL", "patches", "compact", "startup", patchName),
            Path.Combine(files.PatchDirectory, patchName));

        CompactDatabasePatcher.Apply(files.Root);
        CompactDatabasePatcher.Apply(files.Root);

        using var connection = new SqliteConnection($"Data Source={files.Database};Mode=ReadOnly;Pooling=false");
        connection.Open();
        new ItemGameData().Load(connection, connection);

        var gradeBuffs = files.Scalar("""
                                     SELECT group_concat(item_id || ':' || item_grade_id || ':' || buff_id, ',')
                                     FROM (SELECT * FROM item_grade_buffs ORDER BY item_id, item_grade_id);
                                     """);
        var expectedBuffId = hasEnlightenedBuff ? 9001198 : 7946;
        await Assert.That((string)gradeBuffs).IsEqualTo($"31655:7:7946,9001894:7:{expectedBuffId},9001894:8:9001199");
    }

    [Test]
    public async Task CastingInterferencePatch_CorrectsOnlyTheOriginalSpellAccuracyModifier()
    {
        using var files = new PatchFiles();
        files.Execute("""
                      CREATE TABLE unit_modifiers (owner_type TEXT, owner_id INT, linear_level_bonus INT,
                          unit_attribute_id INT, unit_modifier_type_id INT, value INT);
                      INSERT INTO unit_modifiers VALUES
                          ('Buff', 807, 0, 88, 0, -3000), ('Buff', 807, 0, 71, 0, 300),
                          ('Buff', 807, 0, 88, 1, -3000), ('Buff', 807, 0, 88, 0, -200),
                          ('Buff', 26158, 0, 78, 0, -700);
                      """);

        const string patchName = "2026-11-26-casting-interference-accuracy.sql";
        File.Copy(Path.Combine(AppContext.BaseDirectory, "SQL", "patches", "compact", "startup", patchName),
            Path.Combine(files.PatchDirectory, patchName));
        CompactDatabasePatcher.Apply(files.Root);
        CompactDatabasePatcher.Apply(files.Root);

        var modifiers = files.Scalar("""
                                     SELECT group_concat(owner_id || ':' || unit_attribute_id || ':' || value, ',')
                                     FROM (SELECT * FROM unit_modifiers ORDER BY owner_id, unit_attribute_id, unit_modifier_type_id, value);
                                     """);
        await Assert.That((string)modifiers).IsEqualTo("807:71:300,807:88:-300,807:88:-200,807:88:-3000,26158:78:-700");
    }

    [Test]
    [NotInParallel]
    public async Task NavalMinePatch_RestoresTheStartingPhaseForTheShipAttachment()
    {
        using var files = new PatchFiles();
        var sourceData = Path.Combine(AppContext.BaseDirectory, "Data");
        var testData = Path.GetDirectoryName(files.Database)!;
        foreach (var fileName in new[] { "compact.sqlite3", "compact.server.table.sqlite3", "Creatures.xml" })
            File.Copy(Path.Combine(sourceData, fileName), Path.Combine(testData, fileName));

        files.Execute("DELETE FROM doodad_almighties WHERE id = 7367; DROP TABLE IF EXISTS sql_patches_applied;");
        const string patchName = "2026-11-25-seastorm-naval-mine-template.sql";
        File.Copy(Path.Combine(AppContext.BaseDirectory, "SQL", "patches", "compact", "startup", patchName),
            Path.Combine(files.PatchDirectory, patchName));
        CompactDatabasePatcher.Apply(files.Root);

        const BindingFlags staticFields = BindingFlags.Static | BindingFlags.NonPublic;
        var appPath = typeof(FileManager).GetField("_appPath", staticFields)!;
        var singleton = typeof(Singleton<DoodadManager>).GetField("s_instance", staticFields)!;
        var creatures = typeof(DoodadManager).GetField("_creatures", staticFields)!;
        var catalog = typeof(ShipDoodadCollision).GetField("_catalog", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var previousAppPath = appPath.GetValue(null);
        var previousManager = singleton.GetValue(null);
        var previousCreatures = creatures.GetValue(null);
        var previousCatalog = (ShipDoodadModelCatalog)catalog.GetValue(ShipDoodadCollision.Instance);

        try
        {
            var manager = new DoodadManager(null, null, null, null, null);
            appPath.SetValue(null, files.Root);
            singleton.SetValue(null, manager);
            manager.Load();

            var doodad = new Doodad { TemplateId = 7367, Template = manager.GetTemplate(7367) };
            var startingPhase = doodad.GetFuncGroupId();
            await Assert.That(startingPhase).IsEqualTo(20113u);
            await Assert.That(manager.GetFunc(startingPhase, 24010).NextPhase).IsEqualTo(20114);
            await Assert.That((long)files.Scalar("""
                                                 SELECT COUNT(*) FROM slave_doodad_bindings
                                                 WHERE owner_type = 'Slave' AND owner_id = 22 AND doodad_id = 7367;
                                                 """)).IsEqualTo(6L);
        }
        finally
        {
            appPath.SetValue(null, previousAppPath);
            singleton.SetValue(null, previousManager);
            creatures.SetValue(null, previousCreatures);
            ShipDoodadCollision.Instance.SetCatalog(previousCatalog);
            SqliteConnection.ClearAllPools();
        }
    }

    private sealed class PatchFiles : IDisposable
    {
        internal string Root { get; } = Directory.CreateTempSubdirectory("aaemu-compact-patches-").FullName;
        internal string PatchDirectory { get; }
        internal string Database { get; }

        internal PatchFiles()
        {
            PatchDirectory = Directory.CreateDirectory(Path.Combine(Root, "SQL", "patches", "compact", "startup")).FullName;
            Database = Path.Combine(Directory.CreateDirectory(Path.Combine(Root, "Data")).FullName, "compact.sqlite3");
        }

        internal void WritePatch(string name, string sql)
        {
            File.WriteAllText(Path.Combine(PatchDirectory, name), sql);
        }

        internal void Execute(string sql) => Run(sql, scalar: false);

        internal object Scalar(string sql) => Run(sql, scalar: true);

        private object Run(string sql, bool scalar)
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = Database,
                Pooling = false
            }.ToString());
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = sql;
            return scalar ? command.ExecuteScalar() : command.ExecuteNonQuery();
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}

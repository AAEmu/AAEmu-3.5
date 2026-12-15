When your code update needs any changes to the MySQL tables, you will need to put a update script here, and also apply it in the initial sql files one folder up from here.
Files need to be named in the following format;

YYYY-MM-DD_aaemu_XXXX*.sql

Where YYYY-MM-DD is the date you introduced this change, and "XXXX" is either "login" or "game".
Each server applies its own scripts in ordinal filename order while holding the startup lock for the configured database. The updates table records completed scripts and failed attempts. The published server embeds the repository scripts. Installations can add new filenames under SQL/updates.

New databases install the bundled schema and apply outstanding updates automatically. For existing databases, Connections:AutoApplyUpdates controls whether to apply pending updates without a prompt. Aspire and Docker Compose enable this for unattended startup. Compose takes the value from AAEMU_AUTO_APPLY_UPDATES when set. Start with a MySQL account that can install the schema and write the journal. Game needs ALTER and TRIGGER and Login needs REFERENCES. With binary logging enabled, Game trigger creation also depends on log_bin_trust_function_creators and the startup account's privileges.

AAEmu.Commons/Utils/Updater/mysql-bootstrap-baseline.txt lists migrations already represented by the schema snapshots. Add a file to this list only when its changes are present in the bundled schema. A manually populated database without an updates journal can adopt that baseline when its schema contains the expected baseline tables and columns. For an older database, restore its corresponding journal or verify and migrate it before starting the server.

When a missing database is created, the server also loads the bundled sample data from SQL/examples: the default cash-shop tables for Game and the test user for Login. Existing databases are not modified by these examples.

Start a script with -- AAEmu: replay-safe when each statement can safely be repeated after an interruption. Start a script with -- AAEmu: transactional when it contains only transactional DML on InnoDB tables and no transaction control statements. Its changes and the success record then commit together. MySQL DDL commits implicitly. An interrupted or failed unmarked script requires verification before recording it as completed. Historical scripts that drop tables or switch databases require a data-preserving manual migration. Use SKIP only after verifying all listed pending scripts, or record the individually verified scripts in the updates table.

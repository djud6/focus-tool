using Microsoft.Data.Sqlite;

namespace FocusTool.Personal.Storage;

/// <summary>
/// The personal database: tasks, pomodoro sessions, calendar events.
/// </summary>
/// <remarks>
/// A separate file from the enforcement database on purpose. See the remarks on
/// the store interfaces for why; the short version is that the busy side must not
/// be able to damage the side that has to survive a reboot, and the two need
/// different file permissions.
/// </remarks>
public sealed class PersonalDatabase
{
    private readonly string _connectionString;

    public PersonalDatabase(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        DatabasePath = databasePath;

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = true
        }.ToString();
    }

    public string DatabasePath { get; }

    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "FocusTool",
        "personal.db");

    public async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken = default)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode = WAL;";
        await pragma.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        return connection;
    }

    public async Task InitialiseAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(DatabasePath));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            CREATE TABLE IF NOT EXISTS task (
                id               TEXT PRIMARY KEY,
                date             TEXT NOT NULL,
                title            TEXT NOT NULL,
                notes            TEXT NULL,
                status           TEXT NOT NULL,
                completed_at_utc TEXT NULL,
                created_at_utc   TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_task_date ON task (date);

            CREATE TABLE IF NOT EXISTS pomodoro_session (
                id              TEXT    PRIMARY KEY,
                started_at_utc  TEXT    NULL,
                ended_at_utc    TEXT    NULL,
                planned_minutes INTEGER NOT NULL,
                phase           TEXT    NOT NULL,
                outcome         TEXT    NOT NULL,
                task_id         TEXT    NULL
            );

            CREATE INDEX IF NOT EXISTS ix_session_started ON pomodoro_session (started_at_utc);

            CREATE TABLE IF NOT EXISTS calendar_event (
                id        TEXT    PRIMARY KEY,
                title     TEXT    NOT NULL,
                starts_at TEXT    NOT NULL,
                ends_at   TEXT    NOT NULL,
                all_day   INTEGER NOT NULL,
                notes     TEXT    NULL
            );

            CREATE INDEX IF NOT EXISTS ix_event_starts ON calendar_event (starts_at);

            CREATE TABLE IF NOT EXISTS recurring_event (
                id          TEXT    PRIMARY KEY,
                title       TEXT    NOT NULL,
                day_of_week INTEGER NOT NULL,
                start_time  TEXT    NOT NULL,
                end_time    TEXT    NOT NULL,
                notes       TEXT    NULL
            );

            CREATE TABLE IF NOT EXISTS plan_block (
                date       TEXT    NOT NULL,
                position   INTEGER NOT NULL,
                start_time TEXT    NOT NULL,
                end_time   TEXT    NOT NULL,
                kind       TEXT    NOT NULL,
                title      TEXT    NOT NULL,
                task_id    TEXT    NULL,
                PRIMARY KEY (date, position)
            );
            """;

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

        // Columns added after the first release. SQLite has no ADD COLUMN IF NOT EXISTS,
        // so each is checked first; adding is the only migration this database needs.
        await AddColumnIfMissingAsync(connection, "task", "estimate_minutes", "INTEGER NULL", cancellationToken)
            .ConfigureAwait(false);
        await AddColumnIfMissingAsync(connection, "task", "due_date", "TEXT NULL", cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task AddColumnIfMissingAsync(
        SqliteConnection connection, string table, string column, string definition, CancellationToken cancellationToken)
    {
        await using var probe = connection.CreateCommand();
        probe.CommandText = $"SELECT COUNT(*) FROM pragma_table_info('{table}') WHERE name = '{column}';";
        if (Convert.ToInt64(await probe.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false)) > 0) return;

        await using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        await alter.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
